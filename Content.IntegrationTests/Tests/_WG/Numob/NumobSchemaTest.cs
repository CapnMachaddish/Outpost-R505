#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.Preconditions;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.Manager.Definition;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Builds the node schema the numob behaviour editor reads (<c>Tools/_WG/Numob/numob_nodes.json</c>) from every HTN
/// operator and precondition, and fails when the committed one is stale.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobRequirements))]
public sealed class NumobSchemaTest
{
    private const string SchemaPath = "Tools/_WG/Numob/numob_nodes.json";
    private const string WriteVariable = "WG_NUMOB_SCHEMA";

    // A component no node needs by itself, put in a node's component list to see whether the node needs what it lists.
    private const string Probe = "MobPatrol";

    // Most combinations of a node's switches tried for its requirements.
    private const int MaxRows = 512;

    // Operators that fill their key fields rather than read them, by name prefix.
    private static readonly string[] Writers =
    {
        "Pick", "MobPick", "MobFace", "MobFind", "WGPick", "Set", "Add", "Random", "Utility",
    };

    // Writers that also store the range they pick, where every other writer reads its rangeKey.
    private static readonly HashSet<string> RangeWriters = new()
    {
        "WGPickCoverOperator", "WGPickWallOperator",
    };

    [Test]
    public async Task SchemaIsCurrentTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var json = string.Empty;
        await server.WaitAssertion(() => json = Generate(server.EntMan.ComponentFactory, server.ProtoMan));
        await pair.CleanReturnAsync();

        var path = Path.Combine(RepoRoot(), SchemaPath);
        if (Environment.GetEnvironmentVariable(WriteVariable) == "write")
        {
            File.WriteAllText(path, json);
            return;
        }

        var committed = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : string.Empty;
        Assert.That(committed == json,
            $"{SchemaPath} is stale. Set {WriteVariable}=write and run Tools/_WG/Testing/test.ps1 -Test NumobSchemaTest.");
    }

    private static string Generate(IComponentFactory factory, IPrototypeManager prototypes)
    {
        var nodes = new JsonObject();
        var known = new SortedSet<string>(StringComparer.Ordinal);
        var types = typeof(HTNOperator).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsGenericType && t.GetConstructor(Type.EmptyTypes) != null
                && (typeof(HTNOperator).IsAssignableFrom(t) || typeof(HTNPrecondition).IsAssignableFrom(t)))
            .OrderBy(t => t.Name, StringComparer.Ordinal);

        foreach (var type in types)
        {
            nodes.Add(type.Name, Node(type, factory, known));
        }

        foreach (var field in typeof(NPCBlackboard).GetFields(BindingFlags.Public | BindingFlags.Static)
                     .Concat(typeof(NumobBlackboard).GetFields(BindingFlags.Public | BindingFlags.Static)))
        {
            if (field.IsLiteral && field.GetRawConstantValue() is string key)
                known.Add(key);
        }

        if (typeof(NPCBlackboard).GetField("BlackboardDefaults", BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null) is IDictionary defaults)
        {
            foreach (var key in defaults.Keys)
            {
                known.Add((string) key);
            }
        }

        foreach (var prototype in prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.TryComp<HTNComponent>(out var htn, factory))
                continue;

            foreach (var (key, _) in htn.Blackboard)
            {
                known.Add(key);
            }
        }

        var tests = TestCompounds();
        var schema = new JsonObject
        {
            ["generatedBy"] = $"{nameof(NumobSchemaTest)}; set {WriteVariable}=write and run it to regenerate",
            ["defaultRoot"] = NumobSystem.DefaultRoot.Id,
            ["primitiveTask"] = Fields(typeof(HTNPrimitiveTask), new HTNPrimitiveTask(), "operator", "preconditions"),
            ["compoundTask"] = Fields(typeof(HTNCompoundTask), new HTNCompoundTask(), "task"),
            ["knownKeys"] = new JsonArray(known.Select(k => (JsonNode) JsonValue.Create(k)!).ToArray()),
            ["compounds"] = new JsonArray(prototypes.EnumeratePrototypes<HTNCompoundPrototype>().Select(p => p.ID)
                .Where(id => !tests.Contains(id)).Order(StringComparer.Ordinal).Select(id => (JsonNode) JsonValue.Create(id)!).ToArray()),
            ["nodes"] = nodes,
        };

        var options = new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" };
        return schema.ToJsonString(options) + "\n";
    }

    /// <summary>The compounds that only a test defines: every test server loads them, but the game has none of them.</summary>
    private static HashSet<string> TestCompounds()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        return typeof(NumobSchemaTest).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(flags))
            .Where(field => field.GetCustomAttribute<TestPrototypesAttribute>() != null)
            .SelectMany(field => Regex.Matches((string) field.GetValue(null)!, @"- type: htnCompound\s+id: (\S+)"))
            .Select(match => match.Groups[1].Value)
            .ToHashSet();
    }

    private static JsonObject Node(Type type, IComponentFactory factory, SortedSet<string> known)
    {
        var instance = Activator.CreateInstance(type)!;
        var operatorNode = typeof(HTNOperator).IsAssignableFrom(type);
        var node = new JsonObject
        {
            ["kind"] = operatorNode ? "operator" : "precondition",
            ["fullName"] = type.FullName,
            ["numob"] = type.Namespace?.StartsWith("Content.Server._WG.Numob", StringComparison.Ordinal) == true,
            ["fields"] = Fields(type, instance),
        };

        var keys = new JsonArray();
        var writer = operatorNode && Writers.Any(p => type.Name.StartsWith(p, StringComparison.Ordinal));
        foreach (var (member, name) in DataFields(type))
        {
            if (MemberType(member) != typeof(string) || name != "key" && !name.EndsWith("Key", StringComparison.Ordinal))
                continue;

            if (Get(member, instance) is string value && value.Length > 0)
                known.Add(value);

            // A node says so itself where its name doesn't: a find that also reads a key, an action that sets one.
            var writes = member.GetCustomAttribute<NumobKeyAttribute>() is { } declared
                ? declared.Writes
                : writer && (name != "rangeKey" || RangeWriters.Contains(type.Name));
            keys.Add(new JsonObject
            {
                ["field"] = name,
                // A path key is filled by whichever node pathfinds while planning and read by the move after it.
                ["role"] = name == "pathfindKey" ? "both" : writes ? "write" : "read",
            });
        }

        node["keys"] = keys;
        if (!NumobRequirements.Declares(type))
            return node;

        node["requires"] = Requirements(instance, factory);
        if (instance is INumobRequirements && Rows(type, factory) is { } rows)
            node["requiresWhen"] = rows;

        return node;
    }

    /// <summary>What a node that works out its needs from its fields needs, for each combination of its switches.</summary>
    private static JsonArray? Rows(Type type, IComponentFactory factory)
    {
        var switches = new List<(MemberInfo Member, string Name, List<(object Value, JsonNode Json)> Options)>();
        var lists = new List<MemberInfo>();
        foreach (var (member, name) in DataFields(type))
        {
            var memberType = MemberType(member);
            if (memberType == typeof(bool))
            {
                switches.Add((member, name, new() { (false, false), (true, true) }));
            }
            else if (memberType.IsEnum)
            {
                switches.Add((member, name, Enum.GetValues(memberType).Cast<object>()
                    .Select(v => (v, (JsonNode) JsonValue.Create(v.ToString())!)).ToList()));
            }
            else if (ListItem(memberType) is { IsEnum: true } item)
            {
                var options = new List<(object, JsonNode)> { (MakeList(memberType, item), new JsonArray()) };
                foreach (var value in Enum.GetValues(item))
                {
                    options.Add((MakeList(memberType, item, value), new JsonArray(JsonValue.Create(value.ToString()))));
                }

                switches.Add((member, name, options));
            }
            else if (memberType == typeof(ComponentRegistry))
            {
                lists.Add(member);
            }
        }

        var count = switches.Aggregate(1, (total, s) => total * s.Options.Count);
        if (switches.Count == 0 || count > MaxRows)
            return null;

        var rows = new JsonArray();
        var distinct = new HashSet<string>();
        for (var i = 0; i < count; i++)
        {
            var instance = Activator.CreateInstance(type)!;
            var when = new JsonObject();
            var rest = i;
            foreach (var (member, name, options) in switches)
            {
                var (value, json) = options[rest % options.Count];
                rest /= options.Count;
                Set(member, instance, value);
                when[name] = json.DeepClone();
            }

            var row = new JsonObject { ["when"] = when, ["requires"] = Requirements(instance, factory) };
            foreach (var member in lists)
            {
                var registry = new ComponentRegistry
                {
                    { Probe, new EntityPrototype.ComponentRegistryEntry(factory.GetComponent(Probe)) },
                };
                Set(member, instance, registry);
                var needed = new List<Type>();
                NumobRequirements.Collect(instance, needed);
                if (needed.Any(t => factory.GetComponentName(t) == Probe))
                    row["listed"] = DataFields(type).First(f => f.Member == member).Name;
            }

            distinct.Add(row["requires"]!.ToJsonString() + row["listed"]);
            rows.Add(row);
        }

        return distinct.Count > 1 ? rows : null;
    }

    private static JsonArray Requirements(object instance, IComponentFactory factory)
    {
        var needed = new List<Type>();
        NumobRequirements.Collect(instance, needed);
        return new JsonArray(needed.Select(factory.GetComponentName).Distinct().Order(StringComparer.Ordinal)
            .Select(n => (JsonNode) JsonValue.Create(n)!).ToArray());
    }

    private static JsonArray Fields(Type type, object instance, params string[] skip)
    {
        var fields = new JsonArray();
        foreach (var (member, name) in DataFields(type))
        {
            if (skip.Contains(name))
                continue;

            var attribute = member.GetCustomAttribute<DataFieldAttribute>()!;
            var field = new JsonObject { ["name"] = name, ["member"] = member.Name };
            Describe(MemberType(member), field);
            if (attribute.Required)
                field["required"] = true;

            if ((string) field["type"]! != "other")
                field["default"] = Json(Get(member, instance));

            fields.Add(field);
        }

        return fields;
    }

    private static void Describe(Type type, JsonObject field)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            field["nullable"] = true;
            type = underlying;
        }

        if (ListItem(type) is { } item && Kind(item) is { } itemKind and not "other")
        {
            field["type"] = "list";
            field["item"] = itemKind;
            if (item.IsEnum)
                field["values"] = Values(item);

            return;
        }

        field["type"] = Kind(type) ?? "other";
        if (type.IsEnum)
            field["values"] = Values(type);
        else if (Kind(type) == null)
            field["clr"] = Friendly(type);
    }

    private static string? Kind(Type type)
    {
        if (type == typeof(bool))
            return "bool";
        if (type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(short) || type == typeof(byte))
            return "int";
        if (type == typeof(float) || type == typeof(double))
            return "float";
        if (type == typeof(string) || type == typeof(EntProtoId)
            || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ProtoId<>))
            return "string";
        if (type == typeof(TimeSpan))
            return "timespan";
        if (type.IsEnum)
            return "enum";

        return null;
    }

    private static JsonArray Values(Type type)
    {
        return new JsonArray(Enum.GetNames(type).Select(n => (JsonNode) JsonValue.Create(n)!).ToArray());
    }

    private static string Friendly(Type type)
    {
        if (!type.IsGenericType)
            return type.Name;

        var name = type.Name[..type.Name.IndexOf('`')];
        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(Friendly))}>";
    }

    private static JsonNode? Json(object? value)
    {
        return value switch
        {
            null => null,
            bool b => JsonValue.Create(b),
            float f => JsonValue.Create(double.Parse(f.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
            double d => JsonValue.Create(d),
            int or uint or long or short or byte => JsonValue.Create(Convert.ToInt64(value)),
            string s => JsonValue.Create(s),
            EntProtoId id => JsonValue.Create(id.Id),
            TimeSpan t => JsonValue.Create(t.TotalSeconds),
            Enum e => JsonValue.Create(e.ToString()),
            IEnumerable list => new JsonArray(list.Cast<object?>().Select(Json).ToArray()),
            _ => JsonValue.Create(value.ToString()),
        };
    }

    /// <summary>The data fields of a type, base class first, in declaration order.</summary>
    private static IEnumerable<(MemberInfo Member, string Name)> DataFields(Type type)
    {
        var chain = new List<Type>();
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            chain.Insert(0, t);
        }

        foreach (var t in chain)
        {
            var members = t.GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(m => m is FieldInfo or PropertyInfo)
                .OrderBy(m => m.MetadataToken);
            foreach (var member in members)
            {
                if (member.GetCustomAttribute<DataFieldAttribute>() is { } attribute)
                    yield return (member, attribute.Tag ?? DataDefinitionUtility.AutoGenerateTag(member.Name));
            }
        }
    }

    private static Type MemberType(MemberInfo member)
    {
        return member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;
    }

    private static object? Get(MemberInfo member, object instance)
    {
        return member is FieldInfo field ? field.GetValue(instance) : ((PropertyInfo) member).GetValue(instance);
    }

    private static void Set(MemberInfo member, object instance, object? value)
    {
        if (member is FieldInfo field)
            field.SetValue(instance, value);
        else
            ((PropertyInfo) member).SetValue(instance, value);
    }

    private static Type? ListItem(Type type)
    {
        if (type.IsArray)
            return type.GetElementType();

        if (!type.IsGenericType)
            return null;

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(List<>) || definition == typeof(HashSet<>) ? type.GetGenericArguments()[0] : null;
    }

    private static object MakeList(Type listType, Type item, params object[] values)
    {
        if (listType.IsArray)
        {
            var array = Array.CreateInstance(item, values.Length);
            for (var i = 0; i < values.Length; i++)
            {
                array.SetValue(values[i], i);
            }

            return array;
        }

        var list = Activator.CreateInstance(listType)!;
        var add = listType.GetMethod("Add")!;
        foreach (var value in values)
        {
            add.Invoke(list, new[] { value });
        }

        return list;
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SpaceStation14.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.That(directory, Is.Not.Null, "the repository root was not found");
        return directory!.FullName;
    }
}

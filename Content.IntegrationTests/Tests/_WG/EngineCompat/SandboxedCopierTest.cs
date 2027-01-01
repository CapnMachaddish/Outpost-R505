#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// On a sandboxed client the engine refuses to make instances of most types that aren't content. Nothing in a test is
/// sandboxed, so this goes by the types alone.
/// </summary>
[TestFixture]
public sealed class SandboxedCopierTest
{
    /// <summary>For a copier the engine makes the target itself, so it has to be a type it makes for content.</summary>
    [Test]
    public void CopiersAreForTypesTheEngineMakes()
    {
        var refused = new List<string>();
        foreach (var assembly in new[] { typeof(Content.Shared.Entry.EntryPoint).Assembly, typeof(Content.Client.Entry.EntryPoint).Assembly })
        {
            foreach (var serializer in assembly.GetTypes().Where(type => type.GetCustomAttribute<TypeSerializerAttribute>() != null))
            {
                refused.AddRange(serializer.GetInterfaces()
                    .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ITypeCopier<>))
                    .Select(type => type.GetGenericArguments()[0])
                    .Where(type => !IsMade(type))
                    .Select(type => $"{serializer.Name} copies {type.Name}"));
            }
        }

        Assert.That(refused, Is.Empty, "Use ITypeCopyCreator, which makes the copy in content.");
    }

    /// <summary>The engine's own rule (SerializationManager.CanInstantiate).</summary>
    private static bool IsMade(Type type)
    {
        return type.IsValueType
               || type.Assembly.GetName().Name?.StartsWith("Content.") == true
               || type.Namespace?.StartsWith("System.Collections") == true
               || type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.Name == "ContentAccessAllowedAttribute")
               || type.GetInterfaces().Any(one => one.IsGenericType && one.GetGenericTypeDefinition() == typeof(ISerializationGenerated<>));
    }
}
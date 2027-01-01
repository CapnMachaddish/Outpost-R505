#nullable enable
using System.Collections.Generic;
using System.Reflection;
using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// A client fills the list, set or dictionary a component already has when its state arrives. For a component the server
/// added to something mid-round, that is the field's initial value. Without one the client throws, deletes the entity and
/// asks for a full state, again and again, for as long as the entity is in view.
/// </summary>
[TestFixture]
public sealed class WGNetworkedCollectionsTest
{
    /// <summary>Only reptilians have claws, from their prototype. #1376 gives them to others, and gives this field its value.</summary>
    private static readonly HashSet<string> Known = new() { "ClawsComponent.Claws" };

    private static readonly HashSet<Type> Collections = new() { typeof(List<>), typeof(HashSet<>), typeof(Dictionary<,>) };

    [Test]
    public async Task NetworkedCollectionsStartWithAValue()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var factory = client.ResolveDependency<IComponentFactory>();
            var nullability = new NullabilityInfoContext();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Assert.Multiple(() =>
            {
                foreach (var registration in factory.GetAllRegistrations())
                {
                    var type = registration.Type;
                    if (type.Assembly.GetName().Name?.StartsWith("Content.") != true
                        || !type.IsDefined(typeof(AutoGenerateComponentStateAttribute), false))
                        continue;

                    object? component = null;
                    foreach (var field in type.GetFields(flags))
                    {
                        if (!IsNetworkedCollection(field, field.FieldType)
                            || nullability.Create(field).ReadState == NullabilityState.Nullable)
                            continue;

                        component ??= factory.GetComponent(registration);
                        Check(type, field.Name, field.GetValue(component));
                    }

                    foreach (var property in type.GetProperties(flags))
                    {
                        if (!IsNetworkedCollection(property, property.PropertyType)
                            || nullability.Create(property).ReadState == NullabilityState.Nullable)
                            continue;

                        component ??= factory.GetComponent(registration);
                        Check(type, property.Name, property.GetValue(component));
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    private static bool IsNetworkedCollection(MemberInfo member, Type type)
    {
        return member.IsDefined(typeof(AutoNetworkedFieldAttribute), false)
               && type.IsGenericType
               && Collections.Contains(type.GetGenericTypeDefinition());
    }

    private static void Check(Type component, string member, object? value)
    {
        var name = $"{component.Name}.{member}";
        if (!Known.Contains(name))
            Assert.That(value, Is.Not.Null, $"{name} has no initial value; give it \"= new()\".");
    }
}

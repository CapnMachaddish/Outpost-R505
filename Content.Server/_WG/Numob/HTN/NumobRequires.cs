using System.Reflection;

namespace Content.Server._WG.Numob.HTN;

/// <summary>
/// The components a numob HTN node needs. An operator plans only when the mob has them all; a precondition is only
/// met when it has them. Empty when the node needs none.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class NumobRequiresAttribute : Attribute
{
    public readonly Type[] Components;

    public NumobRequiresAttribute(params Type[] components)
    {
        Components = components;
    }
}

/// <summary>A numob HTN node whose needs depend on its fields, such as a precondition that can be inverted.</summary>
public interface INumobRequirements
{
    /// <summary>Adds the components the node needs as it is configured.</summary>
    void GetRequirements(List<Type> required);
}

/// <summary>Reads what numob HTN nodes need.</summary>
public static class NumobRequirements
{
    /// <summary>Adds the components the node needs, from <see cref="INumobRequirements"/> or its attribute.</summary>
    public static void Collect(object node, List<Type> required)
    {
        if (node is INumobRequirements requirements)
        {
            requirements.GetRequirements(required);
            return;
        }

        if (node.GetType().GetCustomAttribute<NumobRequiresAttribute>() is { } attribute)
            required.AddRange(attribute.Components);
    }

    /// <summary>Whether the node type says what it needs, by the attribute or the interface.</summary>
    public static bool Declares(Type type)
    {
        return typeof(INumobRequirements).IsAssignableFrom(type) || type.IsDefined(typeof(NumobRequiresAttribute), false);
    }
}

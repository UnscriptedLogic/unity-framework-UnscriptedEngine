using System;

namespace UnscriptedEngine.Configuration
{
    /// <summary>Hides a serialized field from runtime configuration discovery while keeping it in the Inspector.
    /// Use for authoring-only data, such as object references a configurable component drives.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true)]
    public sealed class NotConfigurableAttribute : Attribute
    {
    }
}

namespace Unrolld.Api.Attributes;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class SkipBodyLoggingAttribute : Attribute;

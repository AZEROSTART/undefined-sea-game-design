#if NETSTANDARD2_1
using System.ComponentModel;

namespace System.Runtime.CompilerServices
{
    // netstandard2.1 does not ship the C# 9+ compiler-required attributes that
    // .NET 10 provides in the BCL. Keep them internal so they do not collide
    // with user scripts or other Unity plugins declaring their own polyfills.
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal sealed class IsExternalInit
    {
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.All, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName)
        {
            FeatureName = featureName;
        }

        public string FeatureName { get; }

        public bool IsOptional { get; init; }
    }

    [AttributeUsage(AttributeTargets.Constructor, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute
    {
    }
}
#endif

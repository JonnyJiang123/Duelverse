using System;

// IL2CPP recognizes this attribute by namespace and name; defining it here keeps
// the native bridge independent of UnityEngine assemblies in both environments.
namespace AOT
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }
}

using System;

namespace LightWars.Core
{
    /// <summary>
    /// Marks performance-critical methods scanned by /infra/tools/alloc_scan.py for GC/alloc hazards.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class HotPathAttribute : Attribute { }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

/// Runs the game-rule tests (NeonCore.Tests, the same ones the cloud runner uses) inside Unity's
/// Test Runner, one NUnit case per test method.
public class NeonCoreSuite
{
    static IEnumerable<TestCaseData> Cases()
    {
        var asm = typeof(NeonCore.Vec2).Assembly;
        foreach (var type in asm.GetTypes().Where(t => t.IsClass && t.Namespace == "NeonCore.Tests" && !t.IsAbstract)
                                            .OrderBy(t => t.Name))
        {
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                                  .Where(m => m.Name.StartsWith("Test") && m.GetParameters().Length == 0)
                                  .OrderBy(m => m.Name))
            {
                yield return new TestCaseData(type, m).SetName($"{type.Name}.{m.Name}");
            }
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void Run(Type type, MethodInfo method)
    {
        var instance = Activator.CreateInstance(type);
        try { method.Invoke(instance, null); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
}

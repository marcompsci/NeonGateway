using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace NeonCore.CoreTests
{
    /// <summary>Finds every class in NeonCore.Tests, runs each public parameterless Test* method on a
    /// fresh instance, prints PASS/FAIL per test and a total. Exit code 1 on any failure.
    /// Pass a substring as the first argument to run only matching tests.</summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : null;
            var types = typeof(NeonCore.Vec2).Assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && t.Namespace == "NeonCore.Tests")
                .OrderBy(t => t.Name);
            int passed = 0, failed = 0;
            var total = Stopwatch.StartNew();
            foreach (var type in types)
            {
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(m => m.Name.StartsWith("Test", StringComparison.Ordinal) && m.GetParameters().Length == 0
                                && m.ReturnType == typeof(void))
                    .OrderBy(m => m.Name);
                foreach (var m in methods)
                {
                    string name = $"{type.Name}.{m.Name}";
                    if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        var instance = Activator.CreateInstance(type);
                        m.Invoke(instance, null);
                        passed++;
                        Console.WriteLine($"PASS {name} ({watch.ElapsedMilliseconds} ms)");
                    }
                    catch (TargetInvocationException e)
                    {
                        failed++;
                        var inner = e.InnerException ?? e;
                        Console.WriteLine($"FAIL {name}: {inner.GetType().Name}: {inner.Message}");
                        if (!(inner is NeonCore.Tests.CheckFailed)) Console.WriteLine(inner.StackTrace);
                    }
                }
            }
            Console.WriteLine($"\n{passed} passed, {failed} failed, {passed + failed} total ({total.Elapsed.TotalSeconds:0.0} s)");
            return failed == 0 ? 0 : 1;
        }
    }
}

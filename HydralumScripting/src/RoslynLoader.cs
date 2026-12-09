using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace HydralumScripting;

// Serves the Roslyn DLLs that the build packed into HydralumScripting.dll ("Roslyn.<name>.dll" resources), so
// the add-on ships as one file. Must be installed before any method that touches a Roslyn type is JIT-compiled.
internal static class RoslynLoader
{
    private const string Prefix = "Roslyn.";
    private static readonly Dictionary<string, Assembly> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        AssemblyLoadContext.Default.Resolving += OnResolving;
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) => Resolve(new AssemblyName(args.Name));
    }

    private static Assembly OnResolving(AssemblyLoadContext context, AssemblyName name) => Resolve(name);

    private static Assembly Resolve(AssemblyName name)
    {
        if (name?.Name == null) return null;

        // Localized message satellites aren't embedded; returning null makes Roslyn use its English messages.
        if (name.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;

        lock (_loaded)
        {
            if (_loaded.TryGetValue(name.Name, out var cached)) return cached;

            var self = typeof(RoslynLoader).Assembly;
            using var stream = self.GetManifestResourceStream(Prefix + name.Name + ".dll");
            if (stream == null) return null;

            var asm = AssemblyLoadContext.Default.LoadFromStream(stream);
            _loaded[name.Name] = asm;
            return asm;
        }
    }

    // Names of the packed Roslyn DLLs (for the startup log).
    public static IEnumerable<string> EmbeddedNames()
    {
        foreach (var res in typeof(RoslynLoader).Assembly.GetManifestResourceNames())
            if (res.StartsWith(Prefix, StringComparison.Ordinal)) yield return Path.GetFileNameWithoutExtension(res.Substring(Prefix.Length));
    }
}

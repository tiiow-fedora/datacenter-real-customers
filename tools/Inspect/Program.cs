using System.Reflection;
class P {
  static string N(Type t) => t.IsGenericType ? t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(N)) + ">" : (t.IsArray ? N(t.GetElementType()) + "[]" : t.Name);
  static void Main(string[] a) {
    var dir = a[0];
    var files = Directory.GetFiles(dir, "*.dll").ToList();
    // MetadataLoadContext needs a real corlib; Il2Cppmscorlib is not one.
    var rt = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
    files.AddRange(Directory.GetFiles(rt, "*.dll"));
    var ml = Path.Combine(dir, "..", "net6");
    if (Directory.Exists(ml)) files.AddRange(Directory.GetFiles(ml, "*.dll"));
    var dep = Path.Combine(dir, "..", "Dependencies");
    if (Directory.Exists(dep)) files.AddRange(Directory.GetFiles(dep, "*.dll", SearchOption.AllDirectories));
    files = files.GroupBy(f => Path.GetFileName(f)).Select(g => g.First()).ToList();
    var mlc = new MetadataLoadContext(new PathAssemblyResolver(files));
    var asmName = Environment.GetEnvironmentVariable("ASM") ?? "Assembly-CSharp.dll";
    var asm = mlc.LoadFromAssemblyPath(Path.Combine(dir, asmName));
    if (a.Length > 1 && a[1] == "--findmethod") {
      foreach (var t in asm.GetTypes()) {
        foreach (var m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)) {
          if (a.Skip(2).Any(k => m.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine($"  {t.FullName}.{m.Name}({string.Join(", ", m.GetParameters().Select(p=>p.ParameterType.Name))}) -> {m.ReturnType.Name}");
        }
      }
      return;
    }
    if (a.Length > 1 && a[1] == "--list") {
      foreach (var t in asm.GetTypes().Where(x => a.Skip(2).Any(k => x.Name.Contains(k, StringComparison.OrdinalIgnoreCase))).OrderBy(x=>x.FullName))
        Console.WriteLine("  " + t.FullName);
      return;
    }
    foreach (var tn in a.Skip(1)) {
      var t = asm.GetTypes().FirstOrDefault(x => x.Name == tn);
      if (t == null) { Console.WriteLine($"### {tn}: NOT FOUND"); continue; }
      Console.WriteLine($"### {t.FullName}  (base {t.BaseType?.Name})");
      foreach (var f in t.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static))
        Console.WriteLine($"    field  {(f.IsStatic?"static ":"")}{N(f.FieldType)} {f.Name}");
      foreach (var m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly))
        Console.WriteLine($"    method {(m.IsStatic?"static ":"")}{N(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(p=>N(p.ParameterType)+" "+p.Name))})");
      Console.WriteLine();
    }
  }
}

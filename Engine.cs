using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Linq; using System.Text.RegularExpressions; using System.Threading;

namespace CodeLens {
  public class Finding { public string File, Severity, Message; public int Line; }
  public class Project {
    public string Root; public int Lines;
    public Dictionary<string, string> Files = new Dictionary<string, string>();
    public HashSet<Tuple<string, string>> Edges = new HashSet<Tuple<string, string>>();
    public List<Finding> Findings = new List<Finding>();
  }
  public static class Engine {
    static readonly string[] Ext = { ".py", ".js", ".jsx", ".ts", ".tsx", ".cs", ".cpp", ".cc", ".h", ".hpp" };
    static readonly string[] Ignore = { ".git", "node_modules", "__pycache__", "bin", "obj", ".venv" };

    public static bool IsCode(string file) { return Ext.Contains(Path.GetExtension(file).ToLower()); }

    public static void Unzip(string zip, string dest) {
      var root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar; long total = 0;
      using (var z = ZipFile.OpenRead(zip)) {
        foreach (var e in z.Entries) {
          var target = Path.GetFullPath(Path.Combine(root, e.FullName));
          if (!target.StartsWith(root) || (total += e.Length) > 500000000) throw new InvalidDataException("Unsafe or too large archive");
          if (e.Name.Length == 0) continue;
          Directory.CreateDirectory(Path.GetDirectoryName(target)); e.ExtractToFile(target, true);
        }
      }
    }

    static IEnumerable<string> Walk(string dir) {
      foreach (var f in Directory.GetFiles(dir)) yield return f;
      foreach (var d in Directory.GetDirectories(dir))
        if (!Ignore.Contains(Path.GetFileName(d)) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
          foreach (var f in Walk(d)) yield return f;
    }

    public static Project Analyze(string root, CancellationToken stop) {
      var p = new Project { Root = Path.GetFullPath(root) };
      var spaces = new Dictionary<string, List<string>>(); var code = new Dictionary<string, string>();
      foreach (var full in Walk(p.Root)) {
        stop.ThrowIfCancellationRequested();
        var rel = full.Substring(p.Root.Length).TrimStart('\\', '/').Replace('\\', '/');
        string text = null;
        try {
          if (new FileInfo(full).Length <= 2000000) { var read = File.ReadAllText(full); if (read.IndexOf('\0') < 0) text = read.Replace("\r\n", "\n"); }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
        p.Files[rel] = text; // null: binary, too large or unreadable
        if (text == null || !IsCode(rel)) continue;
        p.Lines += text.Split('\n').Length;
        code[rel] = Check(p, rel, text);
        foreach (Match m in Regex.Matches(text, @"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline)) {
          if (!spaces.ContainsKey(m.Groups[1].Value)) spaces[m.Groups[1].Value] = new List<string>();
          spaces[m.Groups[1].Value].Add(rel);
        }
      }
      foreach (var pair in code) Imports(p, pair.Key, p.Files[pair.Key], pair.Value, spaces);
      // A file is in a cycle when it can reach itself.
      var next = p.Edges.ToLookup(e => e.Item1, e => e.Item2);
      foreach (var f in p.Files.Keys) {
        stop.ThrowIfCancellationRequested();
        var seen = new HashSet<string>(); var todo = new Stack<string>(next[f]);
        while (todo.Count > 0) { var x = todo.Pop(); if (seen.Add(x)) foreach (var y in next[x]) todo.Push(y); }
        if (seen.Contains(f)) Add(p, f, 1, "Warning", "File is part of a circular dependency");
      }
      return p;
    }

    static void Add(Project p, string f, int line, string severity, string message) {
      p.Findings.Add(new Finding { File = f, Line = line, Severity = severity, Message = message });
    }

    // Blanks comments and strings, then checks bracket balance.
    static string Check(Project p, string file, string s) {
      var o = s.ToCharArray(); bool py = file.EndsWith(".py"), js = Regex.IsMatch(file, @"\.[jt]sx?$");
      var open = new Stack<Tuple<char, int>>(); int line = 1; char last = '('; bool broken = false;
      for (int i = 0; i < s.Length; i++) {
        char c = s[i], n = i + 1 < s.Length ? s[i + 1] : ' '; int end = -1;
        if ((py && c == '#') || (!py && c == '/' && n == '/')) { end = s.IndexOf('\n', i); end = end < 0 ? s.Length - 1 : end - 1; }
        else if (!py && c == '/' && n == '*') { end = s.IndexOf("*/", i + 2); end = end < 0 ? s.Length - 1 : end + 1; }
        else if (c == '"' || c == '\'' || (js && c == '`') || (js && c == '/' && "(,=:[!&|?{};".IndexOf(last) >= 0)) {
          bool triple = py && i + 2 < s.Length && n == c && s[i + 2] == c, verbatim = i > 0 && s[i - 1] == '@';
          int j = i + (triple ? 3 : 1); bool closed = false;
          for (; j < s.Length; j++) {
            if (s[j] == '\\' && !verbatim) { j++; continue; }
            if (triple ? string.CompareOrdinal(s, j, new string(c, 3), 0, 3) == 0 : s[j] == c) { closed = true; if (triple) j += 2; break; }
            if (s[j] == '\n' && !triple && !verbatim && c != '`') break;
          }
          if (!closed && c != '/') Add(p, file, line, "Error", "Unterminated string");
          end = Math.Min(j, s.Length - 1); last = 'a';
        }
        if (end >= 0) { for (; i <= end; i++) if (s[i] == '\n') line++; else o[i] = ' '; i--; continue; }
        if (c == '\n') line++;
        if (!char.IsWhiteSpace(c)) last = c;
        if (broken) continue;
        if ("([{".IndexOf(c) >= 0) open.Push(Tuple.Create(c, line));
        int k = ")]}".IndexOf(c);
        if (k >= 0 && (open.Count == 0 || open.Pop().Item1 != "([{"[k])) { Add(p, file, line, "Error", "Unexpected '" + c + "'"); broken = true; }
      }
      if (!broken && open.Count > 0) Add(p, file, open.Peek().Item2, "Error", "'" + open.Peek().Item1 + "' is never closed");
      return new string(o);
    }

    static string Join(string dir, string rel) {
      var parts = new List<string>();
      foreach (var x in (dir + "/" + rel).Split('/'))
        if (x == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); } else if (x != "." && x != "") parts.Add(x);
      return string.Join("/", parts);
    }

    static void Imports(Project p, string file, string text, string code, Dictionary<string, List<string>> spaces) {
      var dir = file.Contains('/') ? file.Substring(0, file.LastIndexOf('/')) : "";
      var pattern = file.EndsWith(".py") ? @"^[ \t]*(?:from[ \t]+([\w.]+)[ \t]+import|import[ \t]+([\w.]+))"
        : file.EndsWith(".cs") ? @"^[ \t]*using[ \t]+([\w.]+)[ \t]*;"
        : Regex.IsMatch(file, @"\.(cpp|cc|h|hpp)$") ? @"^[ \t]*#[ \t]*include[ \t]+""([^""]+)"""
        : @"\b(?:from|import|require)[ \t]*\(?[ \t]*['""]([^'""\n]+)['""]";
      foreach (Match m in Regex.Matches(text, pattern, RegexOptions.Multiline)) {
        int at = m.Index; while (at < m.Index + m.Length && char.IsWhiteSpace(text[at])) at++;
        if (code[at] == ' ') continue; // inside a comment or string
        var module = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        var names = new List<string>();
        // "from package import a, b" depends on the modules a and b when they are files.
        if (file.EndsWith(".py") && m.Groups[1].Success)
          foreach (Match part in Regex.Matches(Regex.Match(text.Substring(m.Index + m.Length), @"^[ \t]*(\([^)]*\)|[^\n#]*)").Value, @"(?:^|[(,])\s*(\w+)")) {
            var full = module.EndsWith(".") ? module + part.Groups[1].Value : module + "." + part.Groups[1].Value;
            var path = full.TrimStart('.').Replace('.', '/'); int dots = full.Length - full.TrimStart('.').Length;
            var from = dir; for (int i = 1; i < dots; i++) from = Join(from, "..");
            if (p.Files.ContainsKey(Join(from, path + ".py")) || (dots == 0 && p.Files.ContainsKey(path + ".py"))) names.Add(full);
          }
        if (names.Count == 0) names.Add(module);
        foreach (var name in names) {
        var hits = new List<string>();
        if (file.EndsWith(".cs")) { if (spaces.ContainsKey(name)) hits = spaces[name]; }
        else {
          var tries = new List<string>();
          if (file.EndsWith(".py")) {
            int dots = name.Length - name.TrimStart('.').Length; var from = dir;
            for (int i = 1; i < dots; i++) from = Join(from, "..");
            var mod = name.TrimStart('.').Replace('.', '/');
            foreach (var b in new[] { Join(from, mod), dots == 0 ? mod : Join(from, mod) }) { tries.Add(b + ".py"); tries.Add(Join(b, "__init__.py")); }
          } else {
            var q = Join(dir, name); tries.Add(q);
            foreach (var e in Ext) { tries.Add(q + e); tries.Add(q + "/index" + e); }
            tries.Add(name);
          }
          var found = tries.FirstOrDefault(p.Files.ContainsKey);
          if (found != null) hits.Add(found);
          else if (name.StartsWith(".") && Regex.IsMatch(file, @"\.[jt]sx?$") && !Path.HasExtension(name))
            Add(p, file, text.Take(at).Count(c => c == '\n') + 1, "Warning", "Unresolved import " + name);
        }
        foreach (var h in hits) if (h != file) p.Edges.Add(Tuple.Create(file, h));
        }
      }
    }
  }
}

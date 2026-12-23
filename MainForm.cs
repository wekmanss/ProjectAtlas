using System; using System.Drawing; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows.Forms;

namespace CodeLens {
  static class Theme {
    public static Color Back = Hex("#050914"), Deep = Hex("#0A1736"), Panel = Hex("#0B1328"), Line = Hex("#24406E"), Accent = Hex("#3B82F6"),
      Cyan = Hex("#38BDF8"), Text = Hex("#E2ECFF"), Muted = Hex("#7388AD"), Error = Hex("#F87171"), Warning = Hex("#FBBF24");
    static Color Hex(string s) { return ColorTranslator.FromHtml(s); }
  }

  public class MainForm : Form {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    readonly MapControl map = new MapControl();
    readonly Panel content = new Panel { Dock = DockStyle.Fill }, overview = new Panel { Padding = new Padding(36, 28, 36, 28) }, codePage = new Panel();
    readonly RichTextBox summary = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None };
    readonly TreeView files = new TreeView { Dock = DockStyle.Left, Width = 280, BorderStyle = BorderStyle.None, ShowLines = false, FullRowSelect = true, HideSelection = false, ItemHeight = 26 };
    readonly PictureBox picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
    readonly RichTextBox code = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10.5f) };
    readonly DataGridView problems = new DataGridView();
    readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(10, 5, 0, 0) };
    Control[] pages; NavButton[] nav; Project project; CancellationTokenSource stop; string temp;

    public MainForm() {
      Text = "CodeLens Studio"; Size = new Size(1280, 800); Font = new Font("Segoe UI", 9.5f); BackColor = Theme.Back; ForeColor = Theme.Text;
      var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(10), BackColor = Theme.Panel };
      var search = new TextBox { Width = 260, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Back, ForeColor = Theme.Text, Margin = new Padding(20, 7, 0, 0) };
      search.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(1); map.FocusFile(search.Text); } };
      top.Controls.Add(Btn("Open folder", async (s, e) => { using (var d = new FolderBrowserDialog()) if (d.ShowDialog() == DialogResult.OK) await Run(d.SelectedPath, false); }));
      top.Controls.Add(Btn("Open ZIP", async (s, e) => { using (var d = new OpenFileDialog { Filter = "ZIP|*.zip" }) if (d.ShowDialog() == DialogResult.OK) await Run(d.FileName, true); }));
      top.Controls.Add(new Label { Text = "Find file:", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(24, 11, 0, 0) }); search.Margin = new Padding(8, 7, 0, 0); top.Controls.Add(search);

      var side = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 226, FlowDirection = FlowDirection.TopDown, Padding = new Padding(10, 16, 0, 0), BackColor = Theme.Panel };
      nav = new[] { new NavButton(0, "Overview", "What is inside"), new NavButton(1, "Project map", "How files connect"),
        new NavButton(2, "Files", "Browse and read"), new NavButton(3, "Problems", "Things to check") };
      for (int i = 0; i < nav.Length; i++) { int page = i; nav[i].Click += (s, e) => Go(page); side.Controls.Add(nav[i]); }

      overview.Controls.Add(summary); overview.BackColor = summary.BackColor = Theme.Back; codePage.Controls.Add(picture); codePage.Controls.Add(code); codePage.Controls.Add(files);
      foreach (Control c in new Control[] { files, code }) { c.BackColor = Theme.Panel; c.ForeColor = Theme.Text; }
      files.AfterSelect += (s, e) => { if (e.Node.Name.Length > 0) Show(e.Node.Name, 0); };
      map.OpenFile += f => Open(f, 0);
      AllowDrop = true;
      DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
      DragDrop += async (s, e) => { var path = ((string[])e.Data.GetData(DataFormats.FileDrop))[0];
        if (Directory.Exists(path)) await Run(path, false); else if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) await Run(path, true); };
      Style(problems);
      problems.CellDoubleClick += (s, e) => { if (e.RowIndex < 0) return; var r = problems.Rows[e.RowIndex]; var f = (string)r.Cells[1].Value; Open(f, (int)r.Cells[2].Value); };

      pages = new Control[] { overview, map, codePage, problems };
      foreach (var p in pages) { p.Dock = DockStyle.Fill; content.Controls.Add(p); }
      Controls.Add(content); Controls.Add(side); Controls.Add(top); Controls.Add(status);
      status.ForeColor = Theme.Muted; status.Text = "Ready"; Go(1);
    }

    protected override void OnHandleCreated(EventArgs e) {
      base.OnHandleCreated(e);
      // Dark title bar and scrollbars (Windows 10/11; silently skipped elsewhere).
      try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); foreach (var c in new Control[] { files, code, problems, summary }) SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
      catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
    }

    static Button Btn(string text, EventHandler click) {
      var b = new Button { Text = text, AutoSize = true, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text, Cursor = Cursors.Hand, Padding = new Padding(10, 3, 10, 3) };
      b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Theme.Deep; b.Click += click; return b;
    }

    static void Style(DataGridView g) {
      g.BackgroundColor = Theme.Panel; g.BorderStyle = BorderStyle.None; g.GridColor = Theme.Deep; g.EnableHeadersVisualStyles = false;
      g.RowHeadersVisible = false; g.AllowUserToAddRows = false; g.ReadOnly = true; g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
      g.DefaultCellStyle.BackColor = Theme.Panel; g.DefaultCellStyle.ForeColor = Theme.Text; g.DefaultCellStyle.SelectionBackColor = Theme.Line;
      g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Deep; g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Cyan; g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
      g.ColumnHeadersHeight = 34; g.RowTemplate.Height = 30; g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
      g.Columns.Add("s", "Type"); g.Columns.Add("f", "File"); g.Columns.Add("l", "Line"); g.Columns.Add("m", "What is wrong");
      g.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; g.Columns[1].Width = 300;
    }

    void Go(int index) {
      for (int i = 0; i < pages.Length; i++) { pages[i].Visible = i == index; nav[i].Active = i == index; }
    }

    async Task Run(string path, bool zip) {
      if (stop != null) stop.Cancel();
      var mine = stop = new CancellationTokenSource(); status.Text = "Reading files…";
      var dir = zip ? Path.Combine(Path.GetTempPath(), "codelens_" + Guid.NewGuid().ToString("N")) : path;
      try {
        var p = await Task.Run(() => { if (zip) Engine.Unzip(path, dir); return Engine.Analyze(dir, mine.Token); });
        if (mine != stop) return;
        if (zip) { Cleanup(); temp = dir; }
        Display(p);
      } catch (OperationCanceledException) { }
      catch (Exception ex) { status.Text = "Failed"; MessageBox.Show(ex.Message, "CodeLens"); }
    }

    public void Display(Project p) {
      project = p; code.Clear(); files.Nodes.Clear();
      foreach (var path in p.Files.Keys.OrderBy(x => x)) {
        var level = files.Nodes; var parts = path.Split('/');
        for (int i = 0; i < parts.Length; i++) {
          var node = level.Cast<TreeNode>().FirstOrDefault(n => n.Text == parts[i]);
          if (node == null) { node = level.Add(parts[i]); if (i == parts.Length - 1) node.Name = path; }
          level = node.Nodes;
        }
      }
      problems.Rows.Clear(); foreach (var f in p.Findings.OrderBy(x => x.Severity).ThenBy(x => x.File)) problems.Rows.Add(f.Severity, f.File, f.Line, f.Message);
      int errors = p.Findings.Count(x => x.Severity == "Error"), warnings = p.Findings.Count - errors;
      summary.Clear();
      Say(Path.GetFileName(p.Root), 22, Theme.Text);
      Say("Files: " + p.Files.Count + ", including code files: " + p.Files.Keys.Count(Engine.IsCode) + ". Lines of code: " + p.Lines.ToString("N0") + ".", 11, Theme.Muted);
      Say(p.Findings.Count == 0 ? "The basic check found nothing." : "Errors: " + errors + ", warnings: " + warnings + ". See Problems for details.", 11, errors > 0 ? Theme.Error : Theme.Cyan);
      Say("What the project is made of", 14, Theme.Text);
      foreach (var g in p.Files.Keys.GroupBy(f => Path.GetExtension(f).ToLower()).OrderByDescending(g => g.Count()))
        Say((g.Key == "" ? "no extension" : g.Key) + " — " + g.Count(), 11, Theme.Muted);
      Go(1); map.Load(p); status.Text = "Done. Files: " + p.Files.Count;
    }

    void Say(string text, float size, Color color) {
      summary.SelectionStart = summary.TextLength; summary.SelectionFont = new Font("Segoe UI", size); summary.SelectionColor = color;
      summary.SelectedText = text + "\n" + (size > 11 ? "\n" : "");
    }

    void Open(string file, int line) {
      Go(2);
      var todo = new System.Collections.Generic.Stack<TreeNode>(files.Nodes.Cast<TreeNode>());
      while (todo.Count > 0) {
        var n = todo.Pop(); if (n.Name == file) { files.SelectedNode = n; n.EnsureVisible(); break; }
        foreach (TreeNode child in n.Nodes) todo.Push(child);
      }
      Show(file, line);
    }

    void Show(string file, int line) {
      var full = Path.Combine(project.Root, file); var text = project.Files[file];
      var old = picture.Image; picture.Image = null; if (old != null) old.Dispose();
      if (new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp" }.Contains(Path.GetExtension(file).ToLower())) {
        try { using (var stream = File.OpenRead(full)) using (var image = Image.FromStream(stream)) picture.Image = new Bitmap(image); }
        catch (Exception ex) { status.Text = "Could not open the image: " + ex.Message; }
      }
      picture.Visible = picture.Image != null; code.Visible = !picture.Visible;
      if (text == null) { code.Text = "\n   This file cannot be shown as text: it is binary, too large or unavailable."; return; }
      var lines = text.Split('\n');
      code.Text = string.Join("\n", lines.Select((l, i) => (i + 1).ToString().PadLeft(5) + "   " + l));
      if (line < 1 || line > code.Lines.Length) return;
      code.Select(code.GetFirstCharIndexFromLine(line - 1), code.Lines[line - 1].Length); code.SelectionBackColor = Theme.Line; code.ScrollToCaret();
    }

    void Cleanup() { try { if (temp != null) Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    protected override void OnFormClosed(FormClosedEventArgs e) { if (stop != null) stop.Cancel(); Cleanup(); base.OnFormClosed(e); }
  }

  static class Program {
    [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm()); }
  }
}

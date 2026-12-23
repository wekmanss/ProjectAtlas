using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D; using System.Linq; using System.Windows.Forms;

namespace CodeLens {
  class Node { public string Key, Name, Note; public Node Parent; public int Side; public PointF Home, Pos; public float Delay, Alpha, Lit; public Color Fill; }

  // Project in the centre, folders and files branching to both sides. Dependencies appear on hover or click.
  public class MapControl : Control {
    const float W = 190, H = 44, RowGap = 12;
    readonly HashSet<string> closed = new HashSet<string>();
    readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>();
    readonly Stopwatch clock = Stopwatch.StartNew(); readonly Timer timer = new Timer { Interval = 15 };
    readonly Font nameFont = new Font("Segoe UI", 9.5f), folderFont = new Font("Segoe UI", 7.5f);
    Project project; Node selected, hover, dragged; double born;
    float scale = 1, targetScale = 1; PointF offset, target; Point press, last;
    public event Action<string> OpenFile;

    public MapControl() {
      DoubleBuffered = true; SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
      AddButton("Export PNG", 110, Export); AddButton("Reset zoom", 214, Fit);
      timer.Tick += (s, e) => Step(); timer.Start();
    }

    void AddButton(string text, int right, Action action) {
      var b = new Button { Text = text, Size = new Size(96, 30), Location = new Point(Width - right, Height - 44), Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text, Cursor = Cursors.Hand };
      b.FlatAppearance.BorderColor = Theme.Line; b.Click += (s, e) => action(); Controls.Add(b);
    }

    public void Load(Project p) { project = p; closed.Clear(); born = clock.Elapsed.TotalSeconds; Arrange(); Fit(); }

    void Arrange() {
      var before = nodes.ToDictionary(x => x.Key, x => x.Value);
      nodes.Clear(); selected = hover = dragged = null;
      var root = Add("", System.IO.Path.GetFileName(project.Root), project.Files.Count + " files", null, 0, PointF.Empty, .1f, Color.FromArgb(14, 116, 190));
      var groups = project.Files.Keys.GroupBy(f => f.Contains('/') ? f.Substring(0, f.LastIndexOf('/')) : "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key);
      var sides = new[] { new List<IGrouping<string, string>>(), new List<IGrouping<string, string>>() };
      var height = new float[2];
      Func<IGrouping<string, string>, float> size = g => (closed.Contains(g.Key) ? 1 : g.Count()) * (H + RowGap) + 26;
      foreach (var g in groups) { int i = height[1] <= height[0] ? 1 : 0; sides[i].Add(g); height[i] += size(g); }
      for (int i = 0; i < 2; i++) {
        int side = i == 1 ? 1 : -1; float y = -height[i] / 2;
        foreach (var g in sides[i].OrderBy(x => x.Key)) {
          bool shut = closed.Contains(g.Key);
          var folder = Add("dir:" + g.Key, g.Key == "" ? "root files" : g.Key, g.Count() + (shut ? " hidden · click to show" : " files"), root, side,
            new PointF(side * 290, y + (size(g) - 26) / 2), .5f, Color.FromArgb(30, 64, 140));
          int row = 0;
          if (!shut) foreach (var f in g.OrderBy(x => x)) {
            var bad = project.Findings.Where(x => x.File == f).ToList();
            int uses = project.Edges.Count(e => e.Item1 == f), used = project.Edges.Count(e => e.Item2 == f);
            Add(f, f.Substring(f.LastIndexOf('/') + 1), uses + used > 0 ? "imports " + uses + " · used by " + used : Engine.IsCode(f) ? "no links" : "not code",
              folder, side, new PointF(side * 570, y + row++ * (H + RowGap) + H / 2), Math.Min(1f + row * .04f, 2),
              bad.Any(x => x.Severity == "Error") ? Color.FromArgb(160, 54, 72) : bad.Count > 0 ? Color.FromArgb(128, 90, 28)
              : Engine.IsCode(f) ? Color.FromArgb(29, 78, 190) : Color.FromArgb(45, 60, 92));
          }
          y += size(g);
        }
      }
      foreach (var n in nodes.Values) { Node old; if (before.TryGetValue(n.Key, out old)) { n.Pos = old.Pos; n.Alpha = old.Alpha; n.Lit = old.Lit; } else if (n.Parent != null) n.Pos = n.Parent.Pos; }
    }

    Node Add(string key, string name, string note, Node parent, int side, PointF home, float delay, Color fill) {
      return nodes[key] = new Node { Key = key, Name = name, Note = note, Parent = parent, Side = side, Home = home, Delay = delay, Fill = fill };
    }

    public void Fit() {
      selected = null; if (nodes.Count == 0) return;
      float left = nodes.Values.Min(n => n.Home.X) - W / 2, right = nodes.Values.Max(n => n.Home.X) + W / 2;
      float top = nodes.Values.Min(n => n.Home.Y) - H, bottom = nodes.Values.Max(n => n.Home.Y) + H;
      targetScale = Math.Max(.08f, Math.Min(1.2f, Math.Min((Width - 60) / (right - left), (Height - 120) / (bottom - top))));
      target = new PointF(-(left + right) / 2 * targetScale, -(top + bottom) / 2 * targetScale);
    }

    public void FocusFile(string query) {
      var n = nodes.Values.FirstOrDefault(x => query.Length > 0 && x.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
      if (n == null && query.Length > 0 && closed.Count > 0) { closed.Clear(); Arrange(); FocusFile(query); return; }
      if (n == null) return;
      selected = n; targetScale = 1.1f; target = new PointF(-n.Home.X * 1.1f, -n.Home.Y * 1.1f);
    }

    static float Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return (float)(1 - Math.Pow(1 - x, 3)); }
    static float Mix(float a, float b, float k) { return a + (b - a) * k; }
    static Color Fade(Color c, float a) { return Color.FromArgb((int)(Math.Max(0, Math.Min(1, a)) * 255), c); }

    void Step() {
      if (!Visible) return;
      double t = clock.Elapsed.TotalSeconds - born; const float k = .15f;
      scale = Mix(scale, targetScale, k); offset = new PointF(Mix(offset.X, target.X, k), Mix(offset.Y, target.Y, k));
      var focus = selected ?? hover; HashSet<string> related = null;
      if (focus != null && project.Files.ContainsKey(focus.Key)) {
        related = new HashSet<string> { focus.Key };
        foreach (var e in project.Edges) if (e.Item1 == focus.Key || e.Item2 == focus.Key) { related.Add(e.Item1); related.Add(e.Item2); }
      }
      foreach (var n in nodes.Values) {
        float grow = Ease((t - n.Delay) / .8);
        var from = n.Parent == null ? PointF.Empty : n.Parent.Pos;
        var goal = grow < 1 ? new PointF(Mix(from.X, n.Home.X, grow), Mix(from.Y, n.Home.Y, grow)) : n.Home;
        n.Pos = new PointF(Mix(n.Pos.X, goal.X, .2f), Mix(n.Pos.Y, goal.Y, .2f));
        n.Alpha = Mix(n.Alpha, grow, .2f);
        n.Lit = Mix(n.Lit, related != null && n.Parent != null && n.Parent.Parent != null ? (related.Contains(n.Key) ? 1 : .25f) : 1, k);
      }
      Invalidate();
    }

    static GraphicsPath Round(RectangleF r, float d) {
      var p = new GraphicsPath();
      p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
      p.CloseFigure(); return p;
    }

    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics; if (Width < 1 || Height < 1) return;
      g.Clear(Theme.Back); g.SmoothingMode = SmoothingMode.AntiAlias;
      if (project == null) { TextRenderer.DrawText(g, "Drop a project folder or a ZIP archive here", Font, ClientRectangle, Theme.Muted); return; }
      using (var dot = new SolidBrush(Fade(Theme.Line, .5f)))
        for (float x = (offset.X + Width / 2f) % 28; x < Width; x += 28)
          for (float y = (offset.Y + Height / 2f) % 28; y < Height; y += 28) g.FillRectangle(dot, x, y, 1.5f, 1.5f);
      double now = clock.Elapsed.TotalSeconds;
      var state = g.Save();
      g.TranslateTransform(offset.X + Width / 2f, offset.Y + Height / 2f); g.ScaleTransform(scale, scale);
      var focus = selected ?? hover;
      foreach (var n in nodes.Values) {
        if (n.Parent == null) continue;
        var a = new PointF(n.Parent.Pos.X + n.Side * W / 2, n.Parent.Pos.Y); var b = new PointF(n.Pos.X - n.Side * W / 2, n.Pos.Y);
        float mid = (a.X + b.X) / 2;
        using (var pen = new Pen(Fade(Theme.Accent, n.Alpha * (focus == null ? .55f : .2f)), 1.5f)) g.DrawBezier(pen, a, new PointF(mid, a.Y), new PointF(mid, b.Y), b);
      }
      using (var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        foreach (var n in nodes.Values) {
          if (n.Alpha < .02f) continue;
          var box = new RectangleF(n.Pos.X - W / 2, n.Pos.Y - H / 2, W, H);
          using (var path = Round(box, 12)) {
            using (var back = new SolidBrush(Fade(Theme.Panel, n.Alpha))) g.FillPath(back, path);
            using (var fill = new SolidBrush(Fade(n.Fill, n.Alpha * n.Lit))) g.FillPath(fill, path);
            if (n == selected || n == hover) using (var pen = new Pen(Theme.Cyan, 2)) g.DrawPath(pen, path);
          }
          using (var text = new SolidBrush(Fade(Theme.Text, n.Alpha * Math.Max(.45f, n.Lit)))) g.DrawString(n.Name, nameFont, text, new RectangleF(box.X + 6, box.Y + 5, W - 12, 20), format);
          using (var sub = new SolidBrush(Fade(Theme.Text, n.Alpha * n.Lit * .6f))) g.DrawString(n.Note, folderFont, sub, new RectangleF(box.X + 6, box.Y + 25, W - 12, 16), format);
        }
      if (focus != null && project.Files.ContainsKey(focus.Key)) DrawLinks(g, focus, now);
      g.Restore(state);
      if (focus != null && project.Files.ContainsKey(focus.Key)) DrawDetails(g, focus.Key);
      TextRenderer.DrawText(g, "Click a file to see its links: blue line = it imports, amber = it is used by · click a folder to fold it", Font, new Point(14, Height - 34), Theme.Muted);
    }

    void DrawLinks(Graphics g, Node focus, double now) {
      foreach (var edge in project.Edges) {
        if (edge.Item1 != focus.Key && edge.Item2 != focus.Key) continue;
        Node a, b; if (!nodes.TryGetValue(edge.Item1, out a) || !nodes.TryGetValue(edge.Item2, out b)) continue;
        var color = a == focus ? Theme.Cyan : Theme.Warning;
        // Leave from the side facing the centre, so the curve does not run through its own column.
        var p0 = new PointF(a.Pos.X - a.Side * W / 2, a.Pos.Y); var p3 = new PointF(b.Pos.X - b.Side * W / 2, b.Pos.Y);
        var p1 = new PointF(p0.X - a.Side * 110, p0.Y); var p2 = new PointF(p3.X - b.Side * 110, p3.Y);
        using (var pen = new Pen(color, 2.2f)) g.DrawBezier(pen, p0, p1, p2, p3);
        using (var brush = new SolidBrush(color)) g.FillPolygon(brush, new[] { p3, new PointF(p3.X - b.Side * 10, p3.Y - 5), new PointF(p3.X - b.Side * 10, p3.Y + 5) });
        float u = (float)(now * .5 % 1), v = 1 - u;
        g.FillEllipse(Brushes.White, v * v * v * p0.X + 3 * v * v * u * p1.X + 3 * v * u * u * p2.X + u * u * u * p3.X - 3,
          v * v * v * p0.Y + 3 * v * v * u * p1.Y + 3 * v * u * u * p2.Y + u * u * u * p3.Y - 3, 6, 6);
      }
    }

    void DrawDetails(Graphics g, string file) {
      Func<IEnumerable<string>, string> list = x => { var all = x.Select(f => "   " + f).ToList(); return all.Count == 0 ? "   nothing" : string.Join("\n", all.Take(6)) + (all.Count > 6 ? "\n   +" + (all.Count - 6) + " more" : ""); };
      var text = file + "\n\nImports:\n" + list(project.Edges.Where(e => e.Item1 == file).Select(e => e.Item2)) + "\n\nUsed by:\n" + list(project.Edges.Where(e => e.Item2 == file).Select(e => e.Item1));
      var size = TextRenderer.MeasureText(text, Font);
      var box = new Rectangle(14, 14, size.Width + 24, size.Height + 20);
      using (var back = new SolidBrush(Color.FromArgb(235, Theme.Panel))) g.FillRectangle(back, box);
      using (var pen = new Pen(Theme.Line)) g.DrawRectangle(pen, box);
      TextRenderer.DrawText(g, text, Font, new Point(26, 24), Theme.Text);
    }

    Node Hit(Point p) {
      float x = (p.X - offset.X - Width / 2f) / scale, y = (p.Y - offset.Y - Height / 2f) / scale;
      return nodes.Values.LastOrDefault(n => Math.Abs(n.Pos.X - x) < W / 2 && Math.Abs(n.Pos.Y - y) < H / 2);
    }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); press = last = e.Location; dragged = Hit(e.Location); }
    protected override void OnMouseMove(MouseEventArgs e) {
      if (e.Button != MouseButtons.Left) { hover = Hit(e.Location); Cursor = hover == null ? Cursors.Default : Cursors.Hand; return; }
      int dx = e.X - last.X, dy = e.Y - last.Y; last = e.Location;
      if (dragged != null) dragged.Home = new PointF(dragged.Home.X + dx / scale, dragged.Home.Y + dy / scale);
      else { target = new PointF(target.X + dx, target.Y + dy); offset = target; }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
      dragged = null;
      if (Math.Abs(e.X - press.X) + Math.Abs(e.Y - press.Y) >= 5) return;
      var n = Hit(e.Location);
      if (n != null && n.Key.StartsWith("dir:")) { var folder = n.Key.Substring(4); if (!closed.Remove(folder)) closed.Add(folder); Arrange(); }
      else selected = n;
    }
    protected override void OnMouseLeave(EventArgs e) { hover = null; }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { var n = Hit(e.Location); if (n != null && project.Files.ContainsKey(n.Key) && OpenFile != null) OpenFile(n.Key); }
    protected override void OnMouseWheel(MouseEventArgs e) {
      float next = Math.Max(.08f, Math.Min(3, targetScale * (float)Math.Pow(1.0015, e.Delta))), f = next / targetScale;
      float mx = e.X - Width / 2f, my = e.Y - Height / 2f;
      target = new PointF(mx - (mx - target.X) * f, my - (my - target.Y) * f); targetScale = next;
    }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Fit(); }

    void Export() {
      if (project == null) { MessageBox.Show("Open a project first.", "CodeLens"); return; }
      using (var dialog = new SaveFileDialog { Filter = "PNG image|*.png", FileName = "project-map.png" }) {
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try {
          using (var bitmap = new Bitmap(Width, Height)) using (var g = Graphics.FromImage(bitmap)) {
            OnPaint(new PaintEventArgs(g, ClientRectangle)); bitmap.Save(dialog.FileName, System.Drawing.Imaging.ImageFormat.Png);
          }
        } catch (Exception ex) { MessageBox.Show("Could not save the image: " + ex.Message, "CodeLens"); }
      }
    }

    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); nameFont.Dispose(); folderFont.Dispose(); } base.Dispose(disposing); }
  }
}

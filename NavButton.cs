using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Windows.Forms;

namespace CodeLens {
  // Sidebar item: icon, title and a short explanation, with a soft hover.
  public class NavButton : Control {
    readonly int icon; readonly string title, hint; bool hover, active;
    public bool Active { get { return active; } set { active = value; Invalidate(); } }
    public NavButton(int icon, string title, string hint) {
      this.icon = icon; this.title = title; this.hint = hint;
      Size = new Size(206, 58); Margin = new Padding(0, 0, 0, 6); Cursor = Cursors.Hand; DoubleBuffered = true;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Panel);
      if (active || hover)
        using (var path = new GraphicsPath()) using (var fill = new SolidBrush(active ? Color.FromArgb(70, Theme.Accent) : Theme.Deep)) {
          int d = 16, w = Width - 1, h = Height - 1;
          path.AddArc(0, 0, d, d, 180, 90); path.AddArc(w - d, 0, d, d, 270, 90); path.AddArc(w - d, h - d, d, d, 0, 90); path.AddArc(0, h - d, d, d, 90, 90); path.CloseFigure();
          g.FillPath(fill, path);
        }
      using (var pen = new Pen(active ? Theme.Cyan : Theme.Muted, 1.8f)) {
        if (icon == 0) { g.DrawEllipse(pen, 15, 20, 18, 18); g.DrawLine(pen, 24, 28, 24, 33); g.DrawLine(pen, 24, 24, 24, 25); }
        if (icon == 1) { g.DrawLine(pen, 18, 33, 24, 23); g.DrawLine(pen, 24, 23, 31, 33); foreach (var p in new[] { new Point(21, 19), new Point(14, 31), new Point(28, 31) }) g.DrawEllipse(pen, p.X, p.Y, 6, 6); }
        if (icon == 2) g.DrawPolygon(pen, new[] { new Point(15, 21), new Point(22, 21), new Point(25, 24), new Point(34, 24), new Point(34, 37), new Point(15, 37) });
        if (icon == 3) { g.DrawPolygon(pen, new[] { new Point(24, 19), new Point(34, 37), new Point(14, 37) }); g.DrawLine(pen, 24, 26, 24, 31); g.DrawLine(pen, 24, 33, 24, 34); }
      }
      using (var bold = new Font("Segoe UI Semibold", 10.5f)) TextRenderer.DrawText(g, title, bold, new Point(46, 9), Theme.Text);
      using (var small = new Font("Segoe UI", 8.5f)) TextRenderer.DrawText(g, hint, small, new Point(46, 31), Theme.Muted);
    }
  }
}

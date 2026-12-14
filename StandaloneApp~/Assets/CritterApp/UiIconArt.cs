using System;
using System.Collections.Generic;

namespace CritterCrafter.App
{
    /// <summary>The icons of the touch interface. Each has a long-press tooltip where it is used.</summary>
    public enum UiIcon
    {
        Menu, Undo, Redo, New, Open, Save, SaveAs, Sample, Record, Moon, Sun, TextSize,
        Build, Sculpt, Skeleton, Animate, Paint, Export,
        Move, Rotate, Scale, All, BoxSelect, MultiSelect, Frame, Snap,
        Close, Check, Delete, Copy, Paste, Mirror, Up, Down, PlaceCopy, Repeat,
        Grab, Inflate, Deflate, Symmetry,
        Brush, Eraser, Gradient, Fill, Eyedropper, Target, Pencil,
        Play, Pause, ToStart, PrevKey, NextKey, SetKey, DeleteKey,
        ChevronUp, ChevronDown, ChevronLeft, ChevronRight, PanelRight, PanelBottom,
        Eye, EyeOff, Plus, Minus, More, Info,
    }

    /// <summary>
    /// The touch icons, drawn by code: strokes, arcs, discs and polygons on a 24 x 24 grid, rasterised with
    /// anti-aliasing to an alpha mask at whatever pixel size the screen needs (so they stay crisp at every
    /// density). Unity-independent, so the tests can render a contact sheet of them.
    /// </summary>
    public static class UiIconArt
    {
        const float W = 2f;   // default stroke width in grid units

        /// <summary>Coverage (0..1), <paramref name="size"/> x <paramref name="size"/>, top row first.</summary>
        public static float[] Render(UiIcon icon, int size)
        {
            var ops = Shapes(icon);
            var px = new float[size * size];
            float k = 24f / size;          // grid units per pixel
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) * k, v = (y + 0.5f) * k, a = 0f;
                    foreach (var op in ops)
                    {
                        float c = Clamp01(0.5f - op.Distance(u, v) / k) * op.opacity;
                        a = op.erase ? a * (1f - c) : Math.Max(a, c);
                    }
                    px[x + y * size] = a;
                }
            return px;
        }

        // ------------------------------------------------------------------ primitives

        abstract class Op
        {
            public bool erase;
            public float opacity = 1f;
            /// <summary>Signed distance in grid units (negative inside).</summary>
            public abstract float Distance(float x, float y);
        }

        sealed class Stroke : Op
        {
            public float[] pts; public float width; public bool closed;
            public override float Distance(float x, float y)
            {
                float best = float.MaxValue;
                int n = pts.Length / 2, segs = closed ? n : n - 1;
                if (n == 1) best = Len(x - pts[0], y - pts[1]);
                for (int i = 0; i < segs; i++)
                {
                    int j = (i + 1) % n;
                    best = Math.Min(best, SegDist(x, y, pts[i * 2], pts[i * 2 + 1], pts[j * 2], pts[j * 2 + 1]));
                }
                return best - width * 0.5f;
            }
        }

        sealed class Disc : Op
        {
            public float cx, cy, r;
            public override float Distance(float x, float y) => Len(x - cx, y - cy) - r;
        }

        sealed class Poly : Op
        {
            public float[] pts;
            public override float Distance(float x, float y)
            {
                int n = pts.Length / 2;
                float d = float.MaxValue; bool inside = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    float xi = pts[i * 2], yi = pts[i * 2 + 1], xj = pts[j * 2], yj = pts[j * 2 + 1];
                    d = Math.Min(d, SegDist(x, y, xi, yi, xj, yj));
                    if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
                }
                return inside ? -d : d;
            }
        }

        static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static float SegDist(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            float t = l2 > 1e-9f ? Clamp01(((px - ax) * dx + (py - ay) * dy) / l2) : 0f;
            return Len(px - (ax + dx * t), py - (ay + dy * t));
        }

        // ------------------------------------------------------------------ building blocks

        sealed class B
        {
            public readonly List<Op> ops = new List<Op>();
            public B Line(params float[] p) => Add(new Stroke { pts = p, width = W });
            public B LineW(float w, params float[] p) => Add(new Stroke { pts = p, width = w });
            public B Loop(params float[] p) => Add(new Stroke { pts = p, width = W, closed = true });
            public B Fill(params float[] p) => Add(new Poly { pts = p });
            public B FillA(float opacity, params float[] p) => Add(new Poly { pts = p, opacity = opacity });
            public B Dot(float x, float y, float r) => Add(new Disc { cx = x, cy = y, r = r });
            public B Ring(float x, float y, float r, float w = W) => Arc(x, y, r, 0, 360, w);
            public B EraseDot(float x, float y, float r) => Add(new Disc { cx = x, cy = y, r = r, erase = true });
            public B EraseLine(float w, params float[] p) => Add(new Stroke { pts = p, width = w, erase = true });
            public B Rect(float x0, float y0, float x1, float y1) => Loop(x0, y0, x1, y0, x1, y1, x0, y1);
            public B FillRect(float x0, float y0, float x1, float y1, float a = 1f) => FillA(a, x0, y0, x1, y0, x1, y1, x0, y1);

            /// <summary>Arc from a0 to a1 degrees (0 = right, 90 = down, as on screen).</summary>
            public B Arc(float cx, float cy, float r, float a0, float a1, float w = W)
            {
                int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(a1 - a0) / 8f));
                var p = new float[(n + 1) * 2];
                for (int i = 0; i <= n; i++)
                {
                    double a = (a0 + (a1 - a0) * i / n) * Math.PI / 180.0;
                    p[i * 2] = cx + r * (float)Math.Cos(a); p[i * 2 + 1] = cy + r * (float)Math.Sin(a);
                }
                return Add(new Stroke { pts = p, width = w });
            }

            /// <summary>An arrow head at (x, y) pointing along (dx, dy).</summary>
            public B Head(float x, float y, float dx, float dy, float size = 5f)
            {
                float l = Len(dx, dy); dx /= l; dy /= l;
                float nx = -dy, ny = dx;
                return Line(x - dx * size + nx * size, y - dy * size + ny * size, x, y, x - dx * size - nx * size, y - dy * size - ny * size);
            }

            public B Dashed(float x0, float y0, float x1, float y1, float dash = 2.5f, float gap = 2f)
            {
                float l = Len(x1 - x0, y1 - y0), dx = (x1 - x0) / l, dy = (y1 - y0) / l;
                for (float t = 0; t < l; t += dash + gap)
                {
                    float e = Math.Min(l, t + dash);
                    Line(x0 + dx * t, y0 + dy * t, x0 + dx * e, y0 + dy * e);
                }
                return this;
            }

            public B Diamond(float x, float y, float r, bool filled)
                => filled ? Fill(x, y - r, x + r, y, x, y + r, x - r, y) : Loop(x, y - r, x + r, y, x, y + r, x - r, y);

            B Add(Op op) { ops.Add(op); return this; }
        }

        static float[] MirrorX(float[] p) { var q = (float[])p.Clone(); for (int i = 0; i < q.Length; i += 2) q[i] = 24f - q[i]; return q; }

        // ------------------------------------------------------------------ the icons

        static readonly Dictionary<UiIcon, List<Op>> Cache = new Dictionary<UiIcon, List<Op>>();

        static List<Op> Shapes(UiIcon icon)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(icon, out var ops)) return ops;
                var b = new B();
                Draw(icon, b);
                Cache[icon] = b.ops;
                return b.ops;
            }
        }

        static void Draw(UiIcon icon, B b)
        {
            switch (icon)
            {
                case UiIcon.Menu: b.Line(4, 6, 20, 6).Line(4, 12, 20, 12).Line(4, 18, 20, 18); break;
                case UiIcon.Undo:
                case UiIcon.Redo:
                {
                    var hook = new B();
                    hook.Line(5, 9, 14, 9).Arc(14, 14, 5, -90, 90).Line(14, 19, 7, 19).Line(9, 5, 5, 9, 9, 13);
                    foreach (var op in hook.ops)
                    {
                        if (icon == UiIcon.Redo && op is Stroke s) s.pts = MirrorX(s.pts);
                        b.ops.Add(op);
                    }
                    break;
                }
                case UiIcon.New: b.Loop(5, 3, 15, 3, 19, 7, 19, 21, 5, 21).Line(12, 9, 12, 17).Line(8, 13, 16, 13); break;
                case UiIcon.Open: b.Loop(3, 5, 9, 5, 11, 8, 21, 8, 21, 19, 3, 19).Line(3, 11, 21, 11); break;
                case UiIcon.Save: b.Line(4, 14, 4, 20, 20, 20, 20, 14).Line(12, 3, 12, 15).Head(12, 15, 0, 1); break;
                case UiIcon.SaveAs:
                    b.Line(4, 14, 4, 20, 20, 20, 20, 14).Loop(8, 15, 9, 11, 17, 3, 20, 6, 12, 14).Line(15, 5, 18, 8);
                    break;
                case UiIcon.Sample: b.Ring(12, 13, 8).Dot(9, 12, 1.6f).Dot(15, 12, 1.6f).Arc(12, 14, 3, 30, 150, 1.6f).Line(6, 7, 4, 3).Line(18, 7, 20, 3); break;
                case UiIcon.Record: b.Ring(12, 12, 9).Dot(12, 12, 5); break;
                case UiIcon.Moon: b.Dot(12, 12, 8.5f).EraseDot(17, 7.5f, 7.5f); break;
                case UiIcon.Sun:
                    b.Ring(12, 12, 4);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                        b.Line(12 + c * 7.5f, 12 + s * 7.5f, 12 + c * 10f, 12 + s * 10f);
                    }
                    break;
                case UiIcon.TextSize: b.Line(2, 20, 8, 4, 14, 20).Line(4.5f, 14, 11.5f, 14).Ring(18.5f, 16.5f, 3.2f).Line(21.7f, 12.5f, 21.7f, 20.5f); break;

                // ---- steps
                case UiIcon.Build: b.Ring(9, 15, 6).Rect(11, 3, 21, 13).EraseDot(9, 15, 4.4f).Ring(9, 15, 6); break;
                case UiIcon.Sculpt:
                    b.Arc(12, 21, 9, 180, 360).Line(2, 21, 22, 21).Line(12, 2, 12, 9).Head(12, 9, 0, 1, 3.5f);
                    break;
                case UiIcon.Skeleton:
                    b.LineW(2.6f, 7.5f, 16.5f, 16.5f, 7.5f).Dot(5, 15, 2.6f).Dot(9, 19, 2.6f).Dot(15, 5, 2.6f).Dot(19, 9, 2.6f);
                    break;
                case UiIcon.Animate:
                    // a ball on the move
                    b.Ring(16, 12, 5.5f).Line(2.5f, 8, 8, 8).Line(1.5f, 12, 8, 12).Line(2.5f, 16, 8, 16);
                    break;
                case UiIcon.Paint:
                case UiIcon.Brush:
                    b.LineW(2.4f, 20, 3, 12, 11).Loop(10.5f, 11.5f, 12.5f, 13.5f).Fill(11, 12, 13.5f, 14.5f, 10, 19, 4, 21, 6, 15.5f);
                    break;
                case UiIcon.Export: b.Line(4, 12, 4, 20, 20, 20, 20, 12).Line(12, 15, 12, 3).Head(12, 3, 0, -1); break;

                // ---- view tools
                case UiIcon.Move:
                    b.Line(12, 3, 12, 21).Line(3, 12, 21, 12)
                     .Head(12, 3, 0, -1, 3.5f).Head(12, 21, 0, 1, 3.5f).Head(3, 12, -1, 0, 3.5f).Head(21, 12, 1, 0, 3.5f);
                    break;
                case UiIcon.Rotate:
                {
                    // a circle running clockwise from the top right round to the top left, arrow at its end
                    double end = 245 * Math.PI / 180;
                    float ex = 12 + 7.5f * (float)Math.Cos(end), ey = 12 + 7.5f * (float)Math.Sin(end);
                    b.Arc(12, 12, 7.5f, -35, 245).Head(ex, ey, -(float)Math.Sin(end), (float)Math.Cos(end), 3.6f);
                    break;
                }
                case UiIcon.Scale: b.Rect(3, 11, 13, 21).Line(10, 14, 20, 4).Line(14, 4, 20, 4, 20, 10); break;
                case UiIcon.All:
                    b.Ring(12, 12, 9.5f).Line(12, 6, 12, 18).Line(6, 12, 18, 12).Head(12, 6, 0, -1, 2.6f).Head(18, 12, 1, 0, 2.6f).FillRect(4.6f, 17.4f, 7.4f, 20.2f);
                    break;
                case UiIcon.BoxSelect:
                    b.Dashed(3, 3, 21, 3).Dashed(21, 3, 21, 21).Dashed(21, 21, 3, 21).Dashed(3, 21, 3, 3).Dot(12, 12, 2);
                    break;
                case UiIcon.MultiSelect: b.Line(8, 7, 8, 3, 21, 3, 21, 16, 17, 16).Rect(3, 8, 16, 21).Line(9.5f, 11, 9.5f, 18).Line(6, 14.5f, 13, 14.5f); break;
                case UiIcon.Frame:
                    b.Line(3, 8, 3, 3, 8, 3).Line(16, 3, 21, 3, 21, 8).Line(21, 16, 21, 21, 16, 21).Line(8, 21, 3, 21, 3, 16).Dot(12, 12, 3);
                    break;
                case UiIcon.Snap:
                    b.Arc(12, 11, 6.5f, 0, 180, 4f).LineW(4f, 5.5f, 11, 5.5f, 3).LineW(4f, 18.5f, 11, 18.5f, 3).EraseLine(1.4f, 2, 7, 22, 7);
                    break;

                // ---- actions
                case UiIcon.Close: b.Line(6, 6, 18, 18).Line(18, 6, 6, 18); break;
                case UiIcon.Check: b.Line(4.5f, 12.5f, 9.5f, 17.5f, 19.5f, 6.5f); break;
                case UiIcon.Delete:
                    b.Line(4, 6, 20, 6).Line(9, 6, 9, 3.5f, 15, 3.5f, 15, 6).Loop(6, 6, 7, 21, 17, 21, 18, 6).Line(10, 10, 10, 17).Line(14, 10, 14, 17);
                    break;
                case UiIcon.Copy: b.Rect(3, 8, 16, 21).Line(8, 8, 8, 3, 21, 3, 21, 16, 16, 16); break;
                case UiIcon.Paste: b.Loop(5, 5, 19, 5, 19, 21, 5, 21).FillRect(8.5f, 2.5f, 15.5f, 7).Line(9, 12, 15, 12).Line(9, 16, 15, 16); break;
                case UiIcon.Mirror:
                    b.Dashed(12, 2, 12, 22, 2.2f, 1.8f).Fill(10, 6, 10, 18, 2.5f, 18).Loop(14, 6, 14, 18, 21.5f, 18);
                    break;
                case UiIcon.Up: b.Line(12, 20, 12, 5).Head(12, 5, 0, -1, 6); break;
                case UiIcon.Down: b.Line(12, 4, 12, 19).Head(12, 19, 0, 1, 6); break;
                case UiIcon.PlaceCopy: b.Rect(3, 3, 12, 12).Line(10, 10, 19, 19).Line(13, 19, 19, 19, 19, 13).Dot(19, 19, 1.4f); break;
                case UiIcon.Repeat:
                    b.Line(4, 12, 4, 7, 18, 7).Head(19, 7, 1, 0, 3.5f).Line(20, 12, 20, 17, 6, 17).Head(5, 17, -1, 0, 3.5f);
                    break;

                // ---- sculpt
                case UiIcon.Grab:
                    b.Line(2, 20, 6, 20, 8, 18, 10, 13.5f, 12, 12, 14, 13.5f, 16, 18, 18, 20, 22, 20).Line(12, 9, 12, 2.5f).Head(12, 2.5f, 0, -1, 3.2f);
                    break;
                case UiIcon.Inflate: b.Ring(12, 12, 8.5f).Line(12, 7.5f, 12, 16.5f).Line(7.5f, 12, 16.5f, 12); break;
                case UiIcon.Deflate: b.Ring(12, 12, 8.5f).Line(7.5f, 12, 16.5f, 12); break;
                case UiIcon.Symmetry: b.Dashed(12, 2, 12, 22, 2.2f, 1.8f).Arc(12, 12, 7.5f, 100, 260).Arc(12, 12, 7.5f, -80, 80); break;

                // ---- paint
                case UiIcon.Eraser:
                    b.Loop(3, 13, 11, 5, 20, 14, 12, 22).Fill(3, 13, 7, 9, 16, 18, 12, 22).Line(13, 21, 21, 21);
                    break;
                case UiIcon.Gradient:
                    b.Rect(3, 5, 21, 19).FillRect(5.5f, 7.5f, 9.5f, 16.5f).FillRect(10, 7.5f, 14, 16.5f, 0.6f).FillRect(14.5f, 7.5f, 18.5f, 16.5f, 0.28f);
                    break;
                case UiIcon.Fill:
                    b.Loop(3, 11, 10, 4, 17, 11, 10, 18).Fill(3, 11, 17, 11, 10, 18).Dot(20, 18.5f, 2.2f).Fill(20, 13, 18, 17.6f, 22, 17.6f).Line(10, 4, 12.5f, 1.5f);
                    break;
                case UiIcon.Eyedropper:
                    b.LineW(2.2f, 5, 19, 14, 10).LineW(5f, 15, 9, 18.5f, 5.5f).LineW(2.2f, 12, 7, 17, 12).Line(5, 19, 3.5f, 20.5f);
                    break;
                case UiIcon.Target:
                    b.Ring(12, 12, 6.5f).Line(12, 2, 12, 7).Line(12, 17, 12, 22).Line(2, 12, 7, 12).Line(17, 12, 22, 12).Dot(12, 12, 1.8f);
                    break;
                case UiIcon.Pencil: b.Loop(4, 20, 5, 15.5f, 16, 4.5f, 19.5f, 8, 8.5f, 19).Line(13.5f, 7, 17, 10.5f).Fill(4, 20, 4.6f, 17.4f, 6.6f, 19.4f); break;

                // ---- animate
                case UiIcon.Play: b.Fill(7, 4.5f, 19.5f, 12, 7, 19.5f); break;
                case UiIcon.Pause: b.FillRect(6.5f, 5, 10, 19).FillRect(14, 5, 17.5f, 19); break;
                case UiIcon.ToStart: b.FillRect(5, 5, 8, 19).Fill(19, 5, 9.5f, 12, 19, 19); break;
                case UiIcon.PrevKey: b.Diamond(5.5f, 12, 3.2f, true).Fill(20, 5.5f, 11, 12, 20, 18.5f); break;
                case UiIcon.NextKey: b.Diamond(18.5f, 12, 3.2f, true).Fill(4, 5.5f, 13, 12, 4, 18.5f); break;
                case UiIcon.SetKey: b.Diamond(9.5f, 13.5f, 7.5f, true).Line(18.5f, 2.5f, 18.5f, 9.5f).Line(15, 6, 22, 6); break;
                case UiIcon.DeleteKey: b.Diamond(9.5f, 13.5f, 7.5f, false).Line(15, 6, 22, 6); break;

                // ---- chrome
                case UiIcon.ChevronUp: b.Line(5, 15, 12, 8, 19, 15); break;
                case UiIcon.ChevronDown: b.Line(5, 9, 12, 16, 19, 9); break;
                case UiIcon.ChevronLeft: b.Line(15, 5, 8, 12, 15, 19); break;
                case UiIcon.ChevronRight: b.Line(9, 5, 16, 12, 9, 19); break;
                case UiIcon.PanelRight: b.Rect(3, 4, 21, 20).Line(14, 4, 14, 20).FillRect(14, 4, 21, 20, 0.45f); break;
                case UiIcon.PanelBottom: b.Rect(3, 4, 21, 20).Line(3, 13, 21, 13).FillRect(3, 13, 21, 20, 0.45f); break;
                case UiIcon.Eye:
                    b.Arc(12, 20, 11, 226.7f, 313.3f).Arc(12, 4, 11, 46.7f, 133.3f).Dot(12, 12, 3.2f);
                    break;
                case UiIcon.EyeOff:
                    b.Arc(12, 20, 11, 226.7f, 313.3f).Arc(12, 4, 11, 46.7f, 133.3f).Dot(12, 12, 3.2f).EraseLine(5f, 4, 4, 20, 20).Line(4, 4, 20, 20);
                    break;
                case UiIcon.Plus: b.Line(12, 5, 12, 19).Line(5, 12, 19, 12); break;
                case UiIcon.Minus: b.Line(5, 12, 19, 12); break;
                case UiIcon.More: b.Dot(12, 5, 2f).Dot(12, 12, 2f).Dot(12, 19, 2f); break;
                case UiIcon.Info: b.Ring(12, 12, 9.5f).Dot(12, 7.5f, 1.5f).Line(12, 11, 12, 17); break;
                default: b.Ring(12, 12, 8); break;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// The 3D view: an orbit camera (right-drag or Alt+left-drag to turn, middle-drag or Shift+right-drag
    /// to pan, wheel to zoom, F to frame) and conversions between the world and GUI points.
    /// </summary>
    public sealed class Viewport
    {
        public Camera Cam;
        public Rect Area;                 // GUI rect of the view (logical pixels)
        public Vector3 Pivot = new Vector3(0, 0.5f, 0);
        public float Yaw = 35f, Pitch = 15f, Distance = 3f;
        int _drag;                        // 0 none, 1 orbit, 2 pan
        Vector3 _framePivot; float _frameDistance; float _frameT = 1f;

        /// <summary>
        /// Touch mode: a left press that no tool took turns the view once it slides, and a press that
        /// doesn't slide is reported as a tap (see <see cref="TakeTap"/>). Two-finger moves come in through
        /// <see cref="Pan"/> and <see cref="Zoom"/>.
        /// </summary>
        public bool TouchMode;
        Vector2 _downAt, _lastAt, _tapAt;
        bool _moved, _tap;

        /// <summary>A tap on the view since the last call (touch mode), in GUI coordinates.</summary>
        public bool TakeTap(out Vector2 at)
        {
            at = _tapAt;
            bool t = _tap; _tap = false;
            return t;
        }

        /// <summary>Stops a turn or pan in progress (a second finger came down).</summary>
        public void CancelDrag() { _drag = 0; _tap = false; }

        /// <summary>Slides the view by a GUI-pixel delta (the scene follows the fingers).</summary>
        public void Pan(Vector2 guiDelta)
        {
            if (Cam == null) return;
            float k = Distance * 2f * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, Area.height);
            Pivot += (-Cam.transform.right * guiDelta.x + Cam.transform.up * guiDelta.y) * k;
            _frameT = 1f;
        }

        /// <summary>Zooms in by <paramref name="factor"/> (fingers spreading apart: above 1).</summary>
        public void Zoom(float factor)
        {
            if (factor <= 0f) return;
            Distance = Mathf.Clamp(Distance / factor, 0.05f, 200f);
            _frameT = 1f;
        }

        public void Apply()
        {
            if (Cam == null) return;
            // the camera only renders inside the view area
            float s = Ui.Scale;
            Cam.pixelRect = new Rect(Area.x * s, Screen.height - Area.yMax * s, Area.width * s, Area.height * s);
            if (_frameT < 1f)
            {
                _frameT = Mathf.Min(1f, _frameT + Time.unscaledDeltaTime * 5f);
                float t = 1f - Mathf.Pow(1f - _frameT, 3f);
                Pivot = Vector3.Lerp(Pivot, _framePivot, t);
                Distance = Mathf.Lerp(Distance, _frameDistance, t);
            }
            var rot = Quaternion.Euler(Pitch, Yaw + 180f, 0f);
            Cam.transform.SetPositionAndRotation(Pivot - rot * Vector3.forward * Distance, rot);
            Cam.nearClipPlane = Mathf.Max(0.005f, Distance * 0.01f);
            Cam.farClipPlane = Distance * 50f + 10f;
        }

        public void Frame(Bounds b)
        {
            _framePivot = b.center;
            float r = Mathf.Max(b.extents.magnitude, 0.1f);
            _frameDistance = r / Mathf.Sin(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.1f;
            _frameT = 0f;
        }

        /// <summary>Camera navigation; call after tools so they get first pick of the mouse.</summary>
        public bool HandleInput()
        {
            var e = Event.current;
            bool over = Area.Contains(e.mousePosition);
            switch (e.type)
            {
                case EventType.MouseDown when over && TouchMode && e.button == 0 && !e.alt:
                    _drag = 1; _moved = false; _downAt = _lastAt = e.mousePosition;
                    e.Use(); return true;
                case EventType.MouseDrag when TouchMode && _drag == 1:
                {
                    if (!_moved && (e.mousePosition - _downAt).magnitude < 9f) { e.Use(); return true; }
                    _moved = true;
                    var d = e.mousePosition - _lastAt; _lastAt = e.mousePosition;
                    Yaw += d.x * 0.45f;
                    Pitch = Mathf.Clamp(Pitch + d.y * 0.45f, -89f, 89f);
                    _frameT = 1f;
                    e.Use(); return true;
                }
                case EventType.MouseUp when TouchMode && _drag == 1:
                    if (!_moved) { _tap = true; _tapAt = e.mousePosition; }
                    _drag = 0; e.Use(); return true;
                case EventType.MouseDown when over:
                    if (e.button == 1 && !e.shift || e.button == 0 && e.alt) _drag = 1;
                    else if (e.button == 2 || e.button == 1 && e.shift) _drag = 2;
                    else return false;
                    e.Use(); return true;
                case EventType.MouseDrag when _drag != 0:
                    if (_drag == 1)
                    {
                        Yaw += e.delta.x * 0.4f;
                        Pitch = Mathf.Clamp(Pitch + e.delta.y * 0.4f, -89f, 89f);
                    }
                    else
                    {
                        float k = Distance * 2f * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, Area.height);
                        Pivot += (-Cam.transform.right * e.delta.x + Cam.transform.up * e.delta.y) * k;
                    }
                    _frameT = 1f;
                    e.Use(); return true;
                case EventType.MouseUp when _drag != 0:
                    _drag = 0; e.Use(); return true;
                case EventType.ScrollWheel when over:
                    Distance = Mathf.Clamp(Distance * Mathf.Pow(1.1f, e.delta.y > 0 ? 1 : -1), 0.05f, 200f);
                    _frameT = 1f;
                    e.Use(); return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ projection

        /// <summary>World point to GUI point; z is the depth (negative behind the camera).</summary>
        public Vector3 ToGui(Vector3 world)
        {
            var sp = Cam.WorldToScreenPoint(world);
            return new Vector3(sp.x / Ui.Scale, (Screen.height - sp.y) / Ui.Scale, sp.z);
        }

        public Vector2 ToGui2(Vector3 world) => ToGui(world);

        public Ray RayAt(Vector2 gui) => Cam.ScreenPointToRay(new Vector3(gui.x * Ui.Scale, Screen.height - gui.y * Ui.Scale, 0));

        /// <summary>World size that appears about <paramref name="pixels"/> logical pixels big at <paramref name="at"/>.</summary>
        public float WorldSize(Vector3 at, float pixels)
        {
            float d = Vector3.Dot(at - Cam.transform.position, Cam.transform.forward);
            return Mathf.Max(d, 0.01f) * 2f * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, Area.height) * pixels;
        }

        public void WorldLine(Vector3 a, Vector3 b, float width, Color c)
        {
            var pa = ToGui(a); var pb = ToGui(b);
            if (pa.z <= 0 || pb.z <= 0) return;
            Ui.Line(pa, pb, width, c);
        }

        public void WorldCircle(Vector3 center, Vector3 normal, float radius, float width, Color c, int segments = 40)
        {
            Basis(normal, out var u, out var v);
            Vector3 prev = center + u * radius;
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius;
                WorldLine(prev, p, width, c);
                prev = p;
            }
        }

        public static void Basis(Vector3 n, out Vector3 u, out Vector3 v)
        {
            n = n.normalized;
            u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            v = Vector3.Cross(n, u);
        }

        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }

    /// <summary>
    /// Move / rotate / scale handles drawn and dragged in screen space. Move works along world axes
    /// (the centre square moves in the view plane), rotate turns around world axes, scale works along the
    /// object's own axes (the centre square scales evenly). Values are recomputed from the drag start, so
    /// nothing drifts.
    /// </summary>
    public sealed class Gizmo
    {
        /// <summary>All = move arrows, rotate rings and scale boxes at the same time.</summary>
        public enum Mode { Move, Rotate, Scale, All }

        public bool Dragging => _axis >= 0;
        /// <summary>Snap moves to 5 cm and turns to 15 degrees without holding ctrl (the touch snap toggle).</summary>
        public static bool Snap;
        static float GrabTolerance => Ui.Touch ? 20f : 8f;
        static float CentreTolerance => Ui.Touch ? 20f : 9f;
        /// <summary>Drops a drag in progress (a second finger came down).</summary>
        public void Cancel() { _axis = -1; }
        /// <summary>What the current drag does: move, rotate or scale (also in All mode).</summary>
        public Mode ActiveMode => _active;
        int _axis = -1;                   // 0..2 axis, 3 centre
        Mode _active;                     // what the current drag does (matters in All mode)
        int _hover = -1;
        Mode _hoverMode;
        Vector2 _startMouse;
        Vector3 _startPos, _startScale, _startHit;
        Quaternion _startRot;
        Vector3 _grabPoint;
        Plane _plane;

        // sizes in All mode, relative to the arrow length: rings outside the arrows, scale boxes inside
        const float RingK = 1.3f, ScaleK = 0.55f, ArrowGrabFrom = 0.7f;

        static readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };
        static Color AxisColor(int i) => i == 0 ? Ui.AxisX : i == 1 ? Ui.AxisY : i == 2 ? Ui.AxisZ : Ui.Ink;

        static float RingRadius(Mode mode, float len) => mode == Mode.All ? len * RingK : len;
        static float ScaleLength(Mode mode, float len) => mode == Mode.All ? len * ScaleK : len;

        /// <summary>Draws and handles the gizmo. Returns true while it changes the values.</summary>
        public bool Do(Viewport vp, Mode mode, ref Vector3 pos, ref Quaternion rot, ref Vector3 scale)
        {
            var e = Event.current;
            var c = vp.ToGui(pos);
            if (c.z <= 0) return false;
            Vector2 c2 = c;
            float len = vp.WorldSize(pos, Ui.Touch ? 88f : 70f);
            float ringR = RingRadius(mode, len);

            if (e.type == EventType.MouseMove || e.type == EventType.Repaint && !Dragging)
                _hover = Pick(vp, mode, pos, rot, len, e.mousePosition, out _hoverMode);
            if (e.type == EventType.Repaint) Draw(vp, mode, pos, rot, len, Dragging ? _axis : _hover, Dragging ? _active : _hoverMode);

            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                int a = Pick(vp, mode, pos, rot, len, e.mousePosition, out var sub);
                if (a < 0) return false;
                _axis = a; _active = sub; _startMouse = e.mousePosition; _startPos = pos; _startRot = rot; _startScale = scale;
                var ray = vp.RayAt(e.mousePosition);
                var view = vp.Cam.transform.forward;
                if (sub == Mode.Move)
                {
                    if (a == 3) _plane = new Plane(-view, pos);
                    else
                    {
                        var ax = Axes[a];
                        var n = Vector3.Cross(ax, Vector3.Cross(view, ax));
                        _plane = new Plane(n.sqrMagnitude > 1e-6f ? n.normalized : -view, pos);
                    }
                    _startHit = _plane.Raycast(ray, out float d) ? ray.GetPoint(d) : pos;
                }
                if (sub == Mode.Rotate && a < 3)
                {
                    // where on the ring the drag started; dragging along the ring's tangent turns it
                    _grabPoint = ClosestOnRing(vp, pos, Axes[a], ringR, e.mousePosition);
                }
                e.Use();
                return false;
            }

            if (!Dragging) return false;
            if (e.rawType == EventType.MouseUp) { _axis = -1; e.Use(); return false; }
            if (e.type != EventType.MouseDrag) return false;
            e.Use();

            var mouse = e.mousePosition;
            switch (_active)
            {
                case Mode.Move:
                {
                    var ray = vp.RayAt(mouse);
                    if (!_plane.Raycast(ray, out float d)) return false;
                    var delta = ray.GetPoint(d) - _startHit;
                    if (_axis < 3) delta = Axes[_axis] * Vector3.Dot(delta, Axes[_axis]);
                    if (e.control || e.command || Snap) delta = SnapVec(delta, 0.05f);
                    pos = _startPos + delta;
                    return true;
                }
                case Mode.Rotate:
                {
                    float angle;
                    if (_axis == 3)
                        angle = (mouse.x - _startMouse.x) * 0.5f;
                    else
                    {
                        var ax = Axes[_axis];
                        var tangent = Vector3.Cross(ax, _grabPoint - pos).normalized;
                        Vector2 g = vp.ToGui(_grabPoint);
                        Vector2 t = (Vector2)vp.ToGui(_grabPoint + tangent * ringR * 0.2f) - g;
                        float screenR = Mathf.Max(20f, ((Vector2)vp.ToGui(pos + vp.Cam.transform.right * ringR) - c2).magnitude);
                        angle = t.sqrMagnitude > 1e-4f ? Vector2.Dot(mouse - _startMouse, t.normalized) / screenR * Mathf.Rad2Deg : 0f;
                    }
                    if (e.control || e.command || Snap) angle = Mathf.Round(angle / 15f) * 15f;
                    var axis = _axis == 3 ? -vp.Cam.transform.forward : Axes[_axis];
                    rot = Quaternion.AngleAxis(angle, axis) * _startRot;
                    return true;
                }
                default:
                {
                    if (_axis == 3)
                    {
                        float f = Mathf.Max(0.02f, 1f + ((mouse.x - _startMouse.x) - (mouse.y - _startMouse.y)) / 120f);
                        scale = _startScale * f;
                    }
                    else
                    {
                        var ax = _startRot * Axes[_axis];
                        Vector2 sa = (Vector2)vp.ToGui(pos + ax * len) - c2;
                        float f = sa.sqrMagnitude > 1 ? Mathf.Max(0.02f, 1f + Vector2.Dot(mouse - _startMouse, sa.normalized) / sa.magnitude) : 1f;
                        // shift scales evenly from any box
                        if (e.shift) scale = _startScale * f;
                        else { var s = _startScale; s[_axis] *= f; scale = s; }
                    }
                    return true;
                }
            }
        }

        static Vector3 SnapVec(Vector3 v, float s) => new Vector3(Mathf.Round(v.x / s) * s, Mathf.Round(v.y / s) * s, Mathf.Round(v.z / s) * s);

        int Pick(Viewport vp, Mode mode, Vector3 pos, Quaternion rot, float len, Vector2 m, out Mode sub)
        {
            sub = mode == Mode.All ? Mode.Move : mode;
            Vector2 c = vp.ToGui(pos);
            if ((m - c).magnitude < CentreTolerance) return 3;
            int best = -1; float bestD = GrabTolerance;
            if (mode == Mode.All)
            {
                // small scale boxes first, then arrow heads, then rings
                for (int i = 0; i < 3; i++)
                {
                    Vector2 box = vp.ToGui(pos + rot * Axes[i] * len * ScaleK);
                    float d = Mathf.Max(Mathf.Abs(m.x - box.x), Mathf.Abs(m.y - box.y)) - (Ui.Touch ? 6f : 3f);
                    if (d < bestD) { bestD = d; best = i; sub = Mode.Scale; }
                }
                if (best >= 0) return best;
                for (int i = 0; i < 3; i++)
                {
                    float d = Viewport.DistanceToSegment(m, vp.ToGui(pos + Axes[i] * len * ArrowGrabFrom), vp.ToGui(pos + Axes[i] * len));
                    if (d < bestD) { bestD = d; best = i; sub = Mode.Move; }
                }
                for (int i = 0; i < 3; i++)
                {
                    float d = RingDistance(vp, pos, Axes[i], len * RingK, m);
                    if (d < bestD) { bestD = d; best = i; sub = Mode.Rotate; }
                }
                return best;
            }
            for (int i = 0; i < 3; i++)
            {
                float d;
                if (mode == Mode.Rotate) d = RingDistance(vp, pos, Axes[i], len, m);
                else
                {
                    var ax = mode == Mode.Scale ? rot * Axes[i] : Axes[i];
                    d = Viewport.DistanceToSegment(m, c, vp.ToGui(pos + ax * len));
                }
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        static IEnumerable<Vector3> Ring(Vector3 pos, Vector3 axis, float r, int n = 48)
        {
            Viewport.Basis(axis, out var u, out var v);
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                yield return pos + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r;
            }
        }

        static float RingDistance(Viewport vp, Vector3 pos, Vector3 axis, float r, Vector2 m)
        {
            float best = float.MaxValue; Vector2? prev = null;
            foreach (var p in Ring(pos, axis, r))
            {
                Vector2 g = vp.ToGui(p);
                if (prev.HasValue) best = Mathf.Min(best, Viewport.DistanceToSegment(m, prev.Value, g));
                prev = g;
            }
            return best;
        }

        static Vector3 ClosestOnRing(Viewport vp, Vector3 pos, Vector3 axis, float r, Vector2 m)
        {
            float best = float.MaxValue; var bestP = pos;
            foreach (var p in Ring(pos, axis, r, 96))
            {
                float d = ((Vector2)vp.ToGui(p) - m).sqrMagnitude;
                if (d < best) { best = d; bestP = p; }
            }
            return bestP;
        }

        void Draw(Viewport vp, Mode mode, Vector3 pos, Quaternion rot, float len, int hot, Mode hotMode)
        {
            Vector2 c = vp.ToGui(pos);
            var view = vp.Cam.transform.forward;
            bool all = mode == Mode.All;
            for (int i = 0; i < 3; i++)
            {
                if (mode == Mode.Rotate || all) DrawRing(vp, pos, i, RingRadius(mode, len), view, hot == i && (!all || hotMode == Mode.Rotate));
                if (mode == Mode.Move || all) DrawArrow(vp, c, pos + Axes[i] * len, i, hot == i && (!all || hotMode == Mode.Move));
                if (mode == Mode.Scale || all)
                {
                    bool h = hot == i && (!all || hotMode == Mode.Scale);
                    var col = AxisColor(i); if (h) col = Color.Lerp(col, Color.white, 0.35f);
                    Vector2 tip = vp.ToGui(pos + rot * Axes[i] * ScaleLength(mode, len));
                    if (!all) Ui.Line(c, tip, h ? 3f : 2f, col);
                    else Ui.Line(c, tip, 1f, new Color(col.r, col.g, col.b, 0.6f));
                    float b = (h ? 5f : 4f) * (Ui.Touch ? 1.5f : 1f);
                    Ui.Rect(new Rect(tip.x - b, tip.y - b, b * 2, b * 2), col);
                }
            }
            var cc = hot == 3 ? Ui.Clay : Ui.Ink;
            float cr = Ui.Touch ? 10f : 6f;
            if (mode == Mode.Rotate) Ui.Ring(c, cr + 1f, cc);
            else Ui.Outline(new Rect(c.x - cr, c.y - cr, cr * 2, cr * 2), cc);
        }

        static void DrawRing(Viewport vp, Vector3 pos, int i, float r, Vector3 view, bool hot)
        {
            var col = AxisColor(i);
            if (hot) col = Color.Lerp(col, Color.white, 0.35f);
            float w = (hot ? 3f : 2f) + (Ui.Touch ? 1f : 0f);
            // the far half of each ring is drawn faint
            Vector3? prev = null;
            foreach (var p in Ring(pos, Axes[i], r))
            {
                if (prev.HasValue)
                {
                    bool front = Vector3.Dot((prev.Value + p) * 0.5f - pos, view) < 0f;
                    vp.WorldLine(prev.Value, p, front ? w : 1f, front ? col : new Color(col.r, col.g, col.b, 0.25f));
                }
                prev = p;
            }
        }

        static void DrawArrow(Viewport vp, Vector2 c, Vector3 tipWorld, int i, bool hot)
        {
            var col = AxisColor(i);
            if (hot) col = Color.Lerp(col, Color.white, 0.35f);
            float w = (hot ? 3f : 2f) + (Ui.Touch ? 1f : 0f);
            Vector2 tip = vp.ToGui(tipWorld);
            Ui.Line(c, tip, w, col);
            var d = (tip - c).normalized; var n = new Vector2(-d.y, d.x);
            Ui.Line(tip, tip - d * 10 + n * 5, w, col);
            Ui.Line(tip, tip - d * 10 - n * 5, w, col);
        }
    }
}

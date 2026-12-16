using FieldbookCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// The laptop item is held as the game's open laptop model (item property HandMeshfile). The game has no hold-position properties for a plain item and the
    /// model is a world prop, so while it is in hand it is placed here, every frame just before the player's camera draws: true size, the screen facing the
    /// eye (turned from the screen mesh's own normal, so it does not depend on how the prefab happens to be rotated), at chest height in front of the player.
    /// The screen's material (shader GameScreenFlicker, picture slot _Albedo) gets our own texture: the terminal map once it has been opened, else a test pattern.
    /// <c>tbm laptop</c> nudges the placement.
    /// </summary>
    public static class HeldLaptop
    {
        public static Vector3 Pos = new Vector3(0f, -0.12f, 0.7f); // right, up, forward of the camera, to the middle of the screen, in metres
        public static Vector3 Rot = new Vector3(SettingDefaults.ClPitch, SettingDefaults.ClYaw, SettingDefaults.ClRoll);       // the carried (closed) laptop's extra turn in the camera's frame, degrees: z rolls its right side up, as the palm does
        public static Vector3 Hand = new Vector3(SettingDefaults.ClX / 100f, SettingDefaults.ClY / 100f, SettingDefaults.ClZ / 100f); // where the base's underside rests, from the hand (camera's right, up, forward), in metres
        public static float OpenTrim = SettingDefaults.OpTrim / 100f;                             // the open laptop's size against the fit to the window (1 = as fitted)
        public static Vector3 OpenRot = new Vector3(SettingDefaults.OpPitch, SettingDefaults.OpYaw, SettingDefaults.OpRoll);             // the open laptop's turn in the camera's frame, degrees (x pitch, y turn, z roll)
        public static Vector2 OpenShift = new Vector2(SettingDefaults.OpX / 100f, SettingDefaults.OpY / 100f);             // the open laptop moved right and up from the window's middle, in metres at the fit depth
        public static float OpenForward = SettingDefaults.OpZ / 100f; // the open laptop moved toward (positive) or away from the eye, in metres
        public static bool OnHand = true;                           // rest on the hand; off = float at Pos
        public static float Scale = SettingDefaults.ClScale / 100f;                          // 1 = the model's own size (its screen is 0.54 m wide, a desktop monitor); 0.45 is a 0.24 m screen

        private static float previewClosedUntil;

        /// <summary>
        /// The Settings app asks, every frame it is on the Held laptop tab with Closed chosen, for the laptop to be shown as carried although its window is open,
        /// so the closed pose can be tuned. It lapses a moment after the asking stops (the window closed, another tab), so nothing needs switching off.
        /// </summary>
        public static void PreviewClosed()
        {
            previewClosedUntil = Time.time + 0.4f;
        }

        /// <summary>The closed preview is on: the desktop backdrop turns nearly clear so the carried laptop shows through it.</summary>
        public static bool PreviewingClosed
        {
            get { return Time.time < previewClosedUntil; }
        }

        private static Transform held;
        private static Vector3 screenCentre, screenUp, screenNormal, baseBottom; // in the model's own space
        private static bool oriented;
        private static readonly List<Material> screens = new List<Material>();
        private static Texture2D test;
        private static bool hooked;
        private static Transform seen;
        private static readonly List<Light> heldLights = new List<Light>(); // lights in the held model: a glare spot near the crosshair
        private static GameObject closed;      // the closed laptop, carried in the hand while the laptop is not being used
        private static Vector3 closedBottom;   // middle of its underside, in its own space
        private static Vector3 screenRight;   // the glass's width direction, in the model's space
        private static float glassW, glassH;   // the glass's width and height at scale 1 (model units)
        private static Vector4 fit;            // the open window's rectangle on the screen: left, bottom, right, top, in pixels
        private static bool hasFit;
        private static readonly List<Renderer> hiddenArms = new List<Renderer>();
        private const float FitCal = 0.65f;     // measured: fitting to the window drew the glass 1.58 times too large, so the size is scaled back by this
        private const float FitDepth = 0.5f;   // how far ahead the open laptop's screen is drawn when it is fitted to the window, in metres
        private static bool viewing;           // the laptop or the terminal map is open: show the open laptop
        private const string ClosedPath = "@:Entities/Commercial/electronicsLaptopClosedPrefab.prefab";

        public static void Tick()
        {
            if (!hooked)
            {
                hooked = true;
                Camera.onPreCull += PreCull;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var item = me != null && me.inventory != null ? me.inventory.holdingItem : null;
            if (item == null || item.GetItemName() != FbShell.ItemName)
            {
                if (closed != null)
                {
                    UnityEngine.Object.Destroy(closed);
                    closed = null;
                }

                ShowArms();
                hasFit = false;
                held = null;
                seen = null;
                return;
            }

            var t = me.inventory.GetHoldingItemTransform();
            if (t == null)
            {
                held = null;
                return;
            }

            held = t;
            if (t != seen)
            {
                seen = t;
                Inspect(t);
            }

            var wm = me.PlayerUI != null ? me.PlayerUI.windowManager : null;
            viewing = wm != null && wm.IsWindowOpen(XUiC_FbLaptop.Group) && Time.time >= previewClosedUntil;

            hasFit = false;
            if (viewing)
            {
                var xui = me.PlayerUI.xui;
                var win = xui != null ? xui.GetWindow("windowFbLaptop") : null;
                if (win != null && win.UiTransform != null)
                {
                    // the laptop window has a fixed reference sprite (fitRef): the fit follows that, not whatever is showing, so a window dragged or maximized does not rescale the screen
                    var refT = FindByName(win.UiTransform, "fitRef");
                    var b = xui.GetXUiWindowScreenBounds(refT != null ? refT : win.UiTransform);
                    fit = new Vector4(b.min.x, b.min.y, b.max.x, b.max.y);
                    hasFit = b.size.x > 20f && b.size.y > 20f;
                }

                HideArms(me, t);
            }
            else
            {
                ShowArms();
            }

            if (closed == null || closed.transform.parent != t.parent)
            {
                MakeClosed(t);
            }

            if (closed != null)
            {
                closed.SetActive(!viewing);
            }

            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r.enabled != viewing)
                {
                    r.enabled = viewing;
                }
            }

            var tex = Black(); // the glass is plain black: the blue desktop is a sprite of the laptop window (deskBack), so its size and place are the layout settings.
            foreach (var m in screens)
            {
                if (m != null && m.HasProperty("_Albedo") && m.GetTexture("_Albedo") != tex)
                {
                    m.SetTexture("_Albedo", tex);
                }
            }
        }

        private static Transform FindByName(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(false))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>While the open laptop is shown, the first-person arm is hidden (the laptop is not in a hand then).</summary>
        private static void HideArms(EntityPlayerLocal me, Transform keep)
        {
            var ctl = me.emodel != null ? me.emodel.avatarController as AvatarLocalPlayerController : null;
            var arms = ctl != null && ctl.FPSArms != null && ctl.FPSArms.Parts != null ? ctl.FPSArms.Parts.BodyObj : null;
            if (arms == null)
            {
                return;
            }

            foreach (var r in arms.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (r.enabled && !r.transform.IsChildOf(keep))
                {
                    r.enabled = false;
                    hiddenArms.Add(r);
                }
            }
        }

        private static void ShowArms()
        {
            if (hiddenArms.Count == 0)
            {
                return;
            }

            foreach (var r in hiddenArms)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }

            hiddenArms.Clear();
        }

        /// <summary>Just before the player's camera draws, after the animation has moved the hand, put the laptop where it should be.</summary>
        private static void PreCull(Camera c)
        {
            try
            {
                foreach (var l in heldLights)
                {
                    if (l != null && l.enabled)
                    {
                        l.enabled = false; // the game switches it on again in its own update; off just before drawing, it is never lit
                    }
                }

                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                var me = world != null ? world.GetPrimaryPlayer() as EntityPlayerLocal : null;
                if (held == null || me == null || c != me.playerCamera)
                {
                    return;
                }

                var cam = c.transform;
                if (!viewing)
                {
                    if (closed != null && held.parent != null)
                    {
                        var pl = held.parent.lossyScale;
                        closed.transform.localScale = new Vector3(Scale / Mathf.Max(pl.x, 0.0001f), Scale / Mathf.Max(pl.y, 0.0001f), Scale / Mathf.Max(pl.z, 0.0001f));
                        var face = cam.rotation * Quaternion.Euler(Rot); // turns with the view, as the hand does: it rests on the hand, not on the world's level
                        closed.transform.rotation = face;
                        closed.transform.position = held.parent.position + cam.right * Hand.x + cam.up * Hand.y + cam.forward * Hand.z - face * Vector3.Scale(closedBottom, closed.transform.lossyScale);
                    }

                    return;
                }

                if (!oriented)
                {
                    return;
                }

                var parent = held.parent != null ? held.parent.lossyScale : Vector3.one;
                var size = new Vector3(Scale, Scale, Scale); // the model's size along its own axes: one number, or stretched to the window
                var fitTarget = Vector3.zero;
                if (hasFit && glassW > 0.001f && glassH > 0.001f)
                {
                    // The window's rectangle on the screen, seen at FitDepth: the glass is made that wide and that tall, so the window sits on the laptop's screen.
                    var halfH = FitDepth * Mathf.Tan(c.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    var halfW = halfH * c.aspect;
                    var nx = (fit.x + fit.z) * 0.5f / c.pixelWidth * 2f - 1f;
                    var ny = (fit.y + fit.w) * 0.5f / c.pixelHeight * 2f - 1f;
                    fitTarget = cam.position + cam.forward * FitDepth + cam.right * (nx * halfW + OpenShift.x) + cam.up * (ny * halfH + OpenShift.y) + cam.forward * OpenForward;
                    var sw = FitCal * OpenTrim * (fit.z - fit.x) / c.pixelWidth * 2f * halfW / glassW;
                    var sh = FitCal * OpenTrim * (fit.w - fit.y) / c.pixelHeight * 2f * halfH / glassH;
                    var sn = Mathf.Min(sw, sh);
                    var ar = new Vector3(Mathf.Abs(screenRight.x), Mathf.Abs(screenRight.y), Mathf.Abs(screenRight.z));
                    var au = new Vector3(Mathf.Abs(screenUp.x), Mathf.Abs(screenUp.y), Mathf.Abs(screenUp.z));
                    var an = new Vector3(Mathf.Abs(screenNormal.x), Mathf.Abs(screenNormal.y), Mathf.Abs(screenNormal.z));
                    size = ar * sw + au * sh + an * sn;
                }

                held.localScale = new Vector3(size.x / Mathf.Max(parent.x, 0.0001f), size.y / Mathf.Max(parent.y, 0.0001f), size.z / Mathf.Max(parent.z, 0.0001f));

                var hand = !hasFit && OnHand && held.parent != null;
                var anchor = hand ? held.parent.position + cam.right * Hand.x + cam.up * Hand.y + cam.forward * Hand.z : Vector3.zero;
                var target = cam.position + cam.right * Pos.x + cam.up * Pos.y + cam.forward * Pos.z;
                var toEye = -cam.forward; // the screen squarely to the eye: no slant
                var up = Vector3.ProjectOnPlane(cam.up, toEye).normalized;
                var turn = Quaternion.LookRotation(toEye, up) * Quaternion.Inverse(Quaternion.LookRotation(screenNormal, screenUp));
                turn = cam.rotation * Quaternion.Euler(OpenRot) * Quaternion.Inverse(cam.rotation) * turn;
                held.rotation = turn;
                if (hasFit)
                {
                    target = fitTarget;
                }

                held.position = (hand ? anchor : target) - turn * Vector3.Scale(hand ? baseBottom : screenCentre, held.lossyScale);
            }
            catch (Exception e)
            {
                held = null;
                Fb.Log.Warning($"Held laptop placement stopped: {e.Message}");
            }
        }

        /// <summary>Makes our own copy of the closed laptop in the hand, to carry while the laptop is not in use.</summary>
        private static void MakeClosed(Transform t)
        {
            if (closed != null)
            {
                UnityEngine.Object.Destroy(closed);
                closed = null;
            }

            try
            {
                var prefab = DataLoader.LoadAsset<GameObject>(ClosedPath);
                if (prefab == null || t.parent == null)
                {
                    Fb.Log.Warning($"Closed laptop not loaded ({ClosedPath})");
                    return;
                }

                var go = UnityEngine.Object.Instantiate(prefab, t.parent);
                foreach (var l in go.GetComponentsInChildren<Light>(true))
                {
                    Fb.Log.Out($"Closed laptop had a light: {l.name} ({l.type}, range {l.range}, intensity {l.intensity}); removed");
                    UnityEngine.Object.Destroy(l);
                }

                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.Destroy(col);
                }

                var any = false;
                var box = new Bounds();
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                {
                    tr.gameObject.layer = t.gameObject.layer;
                }

                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var m = MeshOf(r);
                    if (m == null)
                    {
                        continue;
                    }

                    var b = BoxIn(go.transform, r, m);
                    if (!any) { box = b; any = true; } else { box.Encapsulate(b); }
                }

                closedBottom = any ? new Vector3(box.center.x, box.min.y, box.center.z) : Vector3.zero;
                closed = go;
                Fb.Log.Out($"Closed laptop made: size {box.size} (model units), underside {closedBottom}");
            }
            catch (Exception e)
            {
                Fb.Log.Warning($"Closed laptop failed: {e.Message}");
            }
        }

        /// <summary>The held model's parts, logged each time it is taken up, and the screen's centre, normal and up worked out from its mesh.</summary>
        private static void Inspect(Transform t)
        {
            screens.Clear();
            heldLights.Clear();
            heldLights.AddRange(t.GetComponentsInChildren<Light>(true));
            oriented = false;
            var s = new StringBuilder("Held laptop: parts");
            Renderer body = null, glass = null;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.materials; // this renderer's own copies, so nothing else changes
                foreach (var m in mats)
                {
                    s.Append("\n   ").Append(r.name).Append(" / ").Append(m.name).Append(" / ").Append(m.shader != null ? m.shader.name : "?");
                    if (r.name.ToLowerInvariant().Contains("screen") || m.name.ToLowerInvariant().Contains("screen"))
                    {
                        screens.Add(m);
                        s.Append("  <- screen");
                    }
                }

                if (r.name == "LOD0") { body = r; }
                if (r.name == "screen_LOD0") { glass = r; }
            }

            foreach (var m in screens)
            {
                Blank(m);
            }

            var bodyMesh = MeshOf(body);
            var glassMesh = MeshOf(glass);
            if (bodyMesh != null && glassMesh != null)
            {
                var bodyBox = BoxIn(t, body, bodyMesh);
                var glassBox = BoxIn(t, glass, glassMesh);
                var n = Vector3.zero;
                var how = "its normals";
                if (glassMesh.isReadable)
                {
                    foreach (var v in glassMesh.normals)
                    {
                        n += v;
                    }
                }

                if (n.sqrMagnitude < 1e-6f)
                {
                    // the mesh is not readable by scripts (a built game): its thin side is the way the glass faces
                    var size = glassMesh.bounds.size;
                    n = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
                    how = "its thin side (the mesh is not readable)";
                }

                n = t.InverseTransformDirection(glass.transform.TransformDirection(n)).normalized;
                var d = glassBox.center - bodyBox.center; // from the middle of the base to the middle of the glass
                if (Vector3.Dot(n, -d) < 0f)
                {
                    n = -n; // the normal is to point toward the side the base is on, which is the side the user sits
                }

                var up = Vector3.ProjectOnPlane(d, n);
                var au = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
                var snap = au.x >= au.y && au.x >= au.z ? new Vector3(Mathf.Sign(up.x), 0f, 0f) : au.y >= au.z ? new Vector3(0f, Mathf.Sign(up.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(up.z));
                var snapped = Vector3.ProjectOnPlane(snap, n); // the model's own axis, not the sideways lean of the two box centres
                if (snapped.sqrMagnitude > 0.25f)
                {
                    up = snapped;
                }
                if (up.sqrMagnitude > 1e-8f && n.sqrMagnitude > 0.5f)
                {
                    screenNormal = n;
                    screenUp = up.normalized;
                    screenCentre = glassBox.center;
                    screenRight = Vector3.Cross(screenUp, screenNormal).normalized;
                    glassW = Mathf.Abs(Vector3.Dot(glassBox.size, new Vector3(Mathf.Abs(screenRight.x), Mathf.Abs(screenRight.y), Mathf.Abs(screenRight.z))));
                    glassH = Mathf.Abs(Vector3.Dot(glassBox.size, new Vector3(Mathf.Abs(screenUp.x), Mathf.Abs(screenUp.y), Mathf.Abs(screenUp.z))));
                    var ab = new Vector3(Mathf.Abs(screenUp.x), Mathf.Abs(screenUp.y), Mathf.Abs(screenUp.z));
                    baseBottom = bodyBox.center - screenUp * Vector3.Dot(bodyBox.extents, ab);
                    oriented = true;
                    var ls = t.lossyScale;
                    s.Append("\nscreen centre ").Append(screenCentre).Append(", normal ").Append(screenNormal).Append(", up ").Append(screenUp)
                     .Append(", from ").Append(how).Append("; body ").Append(Vector3.Scale(bodyBox.size, ls)).Append(" m, glass ").Append(Vector3.Scale(glassBox.size, ls)).Append(" m (at the size it was made)");
                }
            }

            if (!oriented)
            {
                s.Append("\nthe screen's geometry could not be worked out (body " + (bodyMesh != null) + ", glass " + (glassMesh != null) + "): the laptop stays where the game puts it");
            }

            Fb.Log.Out($"{s}");
        }

        /// <summary>The game's screen shader (GameScreenFlicker) draws static and flicker over any picture; the glass is made a plain unlit black instead, the desktop being a sprite of the window.</summary>
        private static void Blank(Material m)
        {
            var names = new StringBuilder();
            for (var i = 0; i < m.shader.GetPropertyCount(); i++)
            {
                names.Append(' ').Append(m.shader.GetPropertyName(i));
            }

            Shader plain = null;
            foreach (var n in new[] { "Unlit/Color", "Hidden/Internal-Colored", "Sprites/Default", "UI/Default", "Unlit/Texture" })
            {
                plain = Shader.Find(n);
                if (plain != null) { break; }
            }

            if (plain != null)
            {
                m.shader = plain;
                m.SetColor("_Color", Color.black);
            }
            else
            {
                // no plain shader in this build: keep the game's screen shader but switch its static and flicker off
                if (m.HasProperty("_Glitchstrength")) { m.SetFloat("_Glitchstrength", 0f); }
                if (m.HasProperty("_FlickerOn5Off1")) { m.SetFloat("_FlickerOn5Off1", 0f); }
                if (m.HasProperty("_EmissionColor")) { m.SetColor("_EmissionColor", Color.black); }
            }

            Fb.Log.Out("Screen material " + m.name + ": was shader with properties" + names + "; now " + m.shader.name);
        }

        private static Mesh MeshOf(Renderer r)
        {
            var skinned = r as SkinnedMeshRenderer;
            if (skinned != null)
            {
                return skinned.sharedMesh;
            }

            var filter = r != null ? r.GetComponent<MeshFilter>() : null;
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>The mesh's box in the model's own space (the model root's axes).</summary>
        private static Bounds BoxIn(Transform root, Renderer r, Mesh mesh)
        {
            var b = mesh.bounds;
            var any = false;
            var box = new Bounds();
            for (var i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (!any) { box = new Bounds(p, Vector3.zero); any = true; } else { box.Encapsulate(p); }
            }

            return box;
        }

        private static Texture2D TestPattern()
        {
            if (test == null)
            {
                const int w = 256, h = 160;
                test = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "TunnelBoringMod.ScreenTest" };
                var px = new Color32[w * h];
                for (var i = 0; i < px.Length; i++)
                {
                    px[i] = new Color32(0, 95, 190, 255); // a plain blue desktop
                }

                test.SetPixels32(px);
                test.Apply(false);
            }

            return test;
        }

        private static Texture2D black;

        private static Texture2D Black()
        {
            if (black == null)
            {
                black = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Fieldbook.ScreenOff" };
                black.SetPixels32(new[] { new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255) });
                black.Apply(false);
            }

            return black;
        }

        public static string Describe()
        {
            return "Held laptop: " + V(Pos) + " (right, up, forward of the eye, to the screen's middle), turn " + V(Rot) + ", size " + Scale.ToString("0.###", CultureInfo.InvariantCulture) + ", " + screens.Count + " screen material(s). Usage: tbm laptop hand <right up forward>|off | pos <right up forward> (when off the hand) | rot <x y z> | scale <s> | reset";
        }

        private static string V(Vector3 v)
        {
            return v.x.ToString("0.###", CultureInfo.InvariantCulture) + " " + v.y.ToString("0.###", CultureInfo.InvariantCulture) + " " + v.z.ToString("0.###", CultureInfo.InvariantCulture);
        }

        public static string Set(List<string> args)
        {
            float a, b, c;
            if (args.Count >= 2 && args[1] == "reset")
            {
                Pos = new Vector3(0f, -0.12f, 0.7f);
                Rot = new Vector3(0f, 0f, 12f);
                Scale = 0.6f;
                Hand = new Vector3(0f, 0.01f, 0.05f);
                OnHand = true;
            }
            else if (args.Count >= 3 && args[1] == "hand" && args[2] == "off")
            {
                OnHand = false;
            }
            else if (args.Count >= 5 && args[1] == "hand" && F(args[2], out a) && F(args[3], out b) && F(args[4], out c))
            {
                Hand = new Vector3(a, b, c);
                OnHand = true;
            }
            else if (args.Count >= 5 && args[1] == "pos" && F(args[2], out a) && F(args[3], out b) && F(args[4], out c))
            {
                Pos = new Vector3(a, b, c);
            }
            else if (args.Count >= 5 && args[1] == "rot" && F(args[2], out a) && F(args[3], out b) && F(args[4], out c))
            {
                Rot = new Vector3(a, b, c);
            }
            else if (args.Count >= 3 && args[1] == "scale" && F(args[2], out a))
            {
                Scale = Mathf.Clamp(a, 0.01f, 5f);
            }

            return Describe();
        }

        private static bool F(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }
    }
}

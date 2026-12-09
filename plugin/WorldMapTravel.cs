using System;
using Il2Cpp;
using Il2CppSiNiSistar2;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.UI.CharaMenu;
using Il2CppSiNiSistar2.UI.Map;
using UnityEngine;
using UnityEngine.UI;
using Il2CppCysharp.Threading.Tasks;

namespace Sanctum.Game
{
    internal sealed class WorldMapTravel
    {
        sealed class Destination
        {
            internal SceneID Scene;
            internal string Label, Red, Blue;
            internal float Fraction;
        }

        internal bool Enabled { get; private set; }
        internal string Message { get; private set; } = "";
        Destination pending;
        SceneID origin;
        float deadline;
        bool started, waitingForLoad, ownsCursor;
        Vector3? expectedLanding;
        int teleportedFrame;
        UniTask loading;
        bool oldVisible;
        CursorLockMode oldLock;
        MapData map;
        RawImage display;
        Road[] roads;
        CharacterMenu menu;
        GUIStyle hint;
        Font font;
        float notifyUntil;

        internal void SetEnabled(bool enabled)
        {
            Enabled = enabled;
            if (!enabled) Cancel();
        }

        void LeaveMap()
        {
            if (ownsCursor)
            {
                Cursor.lockState = oldLock;
                Cursor.visible = oldVisible;
                ownsCursor = false;
            }
            menu = null;
            map = null;
            display = null;
            roads = null;
        }

        internal void Cancel()
        {
            pending = null;
            waitingForLoad = false;
            expectedLanding = null;
            LeaveMap();
        }

        internal void Shutdown()
        {
            Cancel();
            if (font != null) UnityEngine.Object.Destroy(font);
        }

        void Notify(string message)
        {
            Message = message;
            notifyUntil = Time.realtimeSinceStartup + 4;
        }

        void TrackMap()
        {
            var character = ManagerList.UIList == null ? null : ManagerList.UIList.CharacterMenu;
            if (character == null || !character.IsOpen || character.MainMenu == null ||
                character.MainMenu.m_Map == null || !character.MainMenu.m_Map.isOn ||
                character.MapData == null || character.MapData.m_Camera == null)
            {
                if (menu != null || ownsCursor) LeaveMap();
                return;
            }
            if (map != character.MapData || roads == null)
            {
                menu = character;
                map = character.MapData;
                roads = map.GetComponentsInChildren<Road>(true);
                display = null;
            }
            if (map.m_Camera.targetTexture != null && display == null)
            {
                foreach (var image in character.GetComponentsInChildren<RawImage>(true))
                    if (image.isActiveAndEnabled && image.texture == map.m_Camera.targetTexture) { display = image; break; }
            }
            if (Application.isFocused)
            {
                if (!ownsCursor) { oldLock = Cursor.lockState; oldVisible = Cursor.visible; ownsCursor = true; }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        internal void Tick()
        {
            if (!Enabled) return;
            try
            {
                if (pending != null) { Advance(); return; }
                if (PlayerTravel.Player() != null) TrackMap();
                else if (map != null || ownsCursor) LeaveMap();
            }
            catch (Exception ex)
            {
                Notify("传送未完成：" + ex.GetBaseException().Message);
                Cancel();
            }
        }

        // Use the same camera and UV window that draw the native map, including cropped
        // RenderTextures. Screen coordinates here use Unity's bottom-left origin.
        Vector2 Project(Vector3 world)
        {
            var camera = map.m_Camera;
            var uv = camera.WorldToViewportPoint(world);
            if (uv.z <= 0) return new Vector2(float.NaN, float.NaN);
            if (display == null) return camera.ViewportToScreenPoint(uv);
            var rect = display.rectTransform.rect;
            var crop = display.uvRect;
            var local = new Vector3(rect.x + (uv.x - crop.x) / crop.width * rect.width,
                rect.y + (uv.y - crop.y) / crop.height * rect.height, 0);
            return RectTransformUtility.WorldToScreenPoint(DisplayCamera(), display.rectTransform.TransformPoint(local));
        }

        Camera DisplayCamera()
        {
            var canvas = display.canvas.rootCanvas;
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        bool HitTile(Road road, Vector2 screen, out float fraction, out float distance)
        {
            var bounds = road.m_RoadMesh.localBounds;
            var mesh = road.m_RoadMesh.transform;
            Vector3 lo = bounds.min, hi = bounds.max;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z);
                var pixel = Project(mesh.TransformPoint(corner));
                min = Vector2.Min(min, pixel);
                max = Vector2.Max(max, pixel);
            }
            var center = Project(mesh.TransformPoint(bounds.center));
            distance = (screen - center).sqrMagnitude;
            var left = bounds.center; left.x = lo.x;
            var right = bounds.center; right.x = hi.x;
            var a = Project(mesh.TransformPoint(left));
            var span = Project(mesh.TransformPoint(right)) - a;
            fraction = span.sqrMagnitude > 1 ? Mathf.Clamp01(Vector2.Dot(screen - a, span) / span.sqrMagnitude) : .5f;
            return screen.x >= min.x && screen.x <= max.x && screen.y >= min.y && screen.y <= max.y;
        }

        Destination Pick(Vector2 screen)
        {
            if (map.m_Camera.targetTexture != null && display == null)
                throw new InvalidOperationException("地图画面尚未就绪");
            if (display != null ? !RectTransformUtility.RectangleContainsScreenPoint(display.rectTransform, screen, DisplayCamera())
                                : !map.m_Camera.pixelRect.Contains(screen)) return null;
            float radius = Mathf.Clamp(Screen.height * .017f, 9, 32);
            float nearest = radius * radius;
            Destination best = null;
            Destination tile = null;
            float nearestTile = float.PositiveInfinity;
            foreach (var road in roads)
            {
                if (road == null || !road.IsEnable || road.m_RoadMesh == null || road.m_SceneID == SceneID.None) continue;
                var mesh = road.m_RoadMesh.transform;
                Vector2 a = Project(mesh.TransformPoint(road.m_PositionRed)), b = Project(mesh.TransformPoint(road.m_PositionBlue));
                Vector2 span = b - a;
                bool hasSpan = span.sqrMagnitude >= 1;
                float t = hasSpan ? Mathf.Clamp01(Vector2.Dot(screen - a, span) / span.sqrMagnitude) : .5f;
                float tileFraction, tileDistance;
                if (HitTile(road, screen, out tileFraction, out tileDistance) && tileDistance < nearestTile)
                {
                    nearestTile = tileDistance;
                    tile = RoadTarget(road, hasSpan ? t : tileFraction);
                }
                if (!hasSpan) continue;
                float distance = (screen - (a + span * t)).sqrMagnitude;
                if (!(distance <= nearest)) continue;
                nearest = distance;
                best = RoadTarget(road, t);
            }
            if (best == null) best = tile;
            // An icon covers the end of its roads. Give the visible icon its own hit area.
            float iconDistance = radius * radius;
            foreach (var place in map.m_LocationArray)
            {
                if (place == null || !place.IsEnable) continue;
                float distance = (screen - Project(place.transform.position)).sqrMagnitude;
                if (!(distance <= iconDistance)) continue;
                var scene = place.TravelSceneID;
                if (scene == SceneID.None)
                {
                    var locations = ManagerList.Map.LocationData.m_OneLocationArray;
                    foreach (var location in locations)
                    {
                        if (location == null || location.LocationType != place.m_LocationType || location.m_OneSceneArray == null) continue;
                        foreach (var room in location.m_OneSceneArray)
                            if (room != null && room.SceneID != SceneID.None) { scene = room.SceneID; break; }
                        break;
                    }
                }
                if (scene == SceneID.None) continue;
                iconDistance = distance;
                best = new Destination { Scene = scene, Label = place.TravelPositionLabel ?? "" };
            }
            return best;
        }

        static Destination RoadTarget(Road road, float fraction)
        {
            return new Destination { Scene = road.IsPlayerOnRoad() ? ManagerList.Sequence.ActvieSceneID : road.m_SceneID,
                Red = road.m_TagNameRed, Blue = road.m_TagNameBlue, Fraction = fraction };
        }

        internal void Draw()
        {
            if (!Enabled) return;
            bool open = menu != null && map != null && menu.IsOpen && pending == null;
            var ev = Event.current;
            if (ev.type == EventType.Repaint && (open || Time.realtimeSinceStartup < notifyUntil))
            {
                if (hint == null)
                {
                    font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei UI", 18);
                    hint = new GUIStyle(GUI.skin.box);
                    if (font != null) hint.font = font;
                    hint.alignment = TextAnchor.MiddleCenter;
                }
                float scale = Mathf.Clamp(Screen.height / 850f, .75f, 2f);
                hint.fontSize = (int)(16 * scale);
                float w = Mathf.Min(Screen.width - 12, 445 * scale);
                string text = Time.realtimeSinceStartup < notifyUntil ? Message : "地图传送已开启  ·  左键点击道路或地点";
                GUI.Box(new Rect((Screen.width - w) / 2, 8, w, 31 * scale), text, hint);
            }
            if (!open) return;
            if (ev.type != EventType.MouseDown || ev.button != 0) return;
            try
            {
                var selected = Pick(new Vector2(ev.mousePosition.x, Screen.height - ev.mousePosition.y));
                if (selected == null) { Notify("请点击地图上显示的道路或地点"); return; }
                ev.Use();
                origin = ManagerList.Sequence.ActvieSceneID;
                menu.ForceClose();
                LeaveMap();
                pending = selected;
                started = waitingForLoad = false;
                deadline = Time.realtimeSinceStartup + 30;
                Message = "正在前往 " + selected.Scene;
            }
            catch (Exception ex) { Notify(ex.GetBaseException().Message); }
        }

        void Advance()
        {
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("等待目标场景超时");
            if (waitingForLoad)
            {
                if (loading.Status == UniTaskStatus.Pending) return;
                waitingForLoad = false;
                loading.GetAwaiter().GetResult();
            }
            var player = PlayerTravel.Player();
            if (player == null || player.ActorHandler == null) return;
            var characterMenu = ManagerList.UIList == null ? null : ManagerList.UIList.CharacterMenu;
            if (characterMenu != null && characterMenu.IsOpen) return;
            var current = ManagerList.Sequence.ActvieSceneID;
            if (!started)
            {
                if (current != origin) throw new InvalidOperationException("出发场景已改变");
                started = true;
                // The native transition also releases interactions and camera constraints
                // when the selected road is in the same room.
                loading = ManagerList.Sequence.CommonChangeScene(pending.Scene, pending.Label ?? "", null,
                    new Il2CppSystem.Threading.CancellationToken(), false);
                waitingForLoad = true;
                return;
            }
            if (current != pending.Scene) throw new InvalidOperationException("未进入所选场景");
            if (pending.Label == null)
            {
                if (!expectedLanding.HasValue)
                {
                    var point = RoadLanding(pending, player.Position.z);
                    player.ActorHandler.SetVelocity(Vector3.zero);
                    player.Teleport(point, true, false);
                    if (ManagerList.Camera != null) ManagerList.Camera.RequestApplyPlayerWarpPosition();
                    expectedLanding = point;
                    teleportedFrame = Time.frameCount;
                    return;
                }
                if (Time.frameCount == teleportedFrame) return;
                if (Mathf.Abs(player.Position.x - expectedLanding.Value.x) > .35f)
                    throw new InvalidOperationException("角色未到达所选道路位置");
            }
            Notify("已传送至 " + current + "  ·  X " + player.Position.x.ToString("0.00"));
            expectedLanding = null;
            pending = null;
        }

        static Vector3 RoadLanding(Destination target, float depth)
        {
            Vector3? red = null, blue = null;
            var tags = ManagerList.Map.MapPositionTagArray;
            if (tags != null)
                foreach (var tag in tags)
                {
                    if (tag == null) continue;
                    if (tag.TagName == target.Red) red = tag.Position;
                    if (tag.TagName == target.Blue) blue = tag.Position;
                }
            if (!red.HasValue || !blue.HasValue || Mathf.Abs(red.Value.x - blue.Value.x) < .01f)
                throw new InvalidOperationException("目标场景缺少这段道路的定位标记");
            var point = Vector3.Lerp(red.Value, blue.Value, target.Fraction);
            point.z = depth;
            float range = Mathf.Max(32, Mathf.Abs(red.Value.y - blue.Value.y) + 16);
            var hits = Physics.RaycastAll(point + Vector3.up * range, Vector3.down, range * 2,
                LayerConst.GroundIncOneWayLayerMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3? landing = null;
            foreach (var hit in hits)
            {
                float distance = Mathf.Abs(hit.point.y - point.y);
                if (hit.normal.y < .5f || distance >= nearest) continue;
                nearest = distance;
                landing = hit.point + Vector3.up * .06f;
            }
            if (!landing.HasValue) throw new InvalidOperationException("所选道路位置没有可站立的地面");
            return landing.Value;
        }
    }
}

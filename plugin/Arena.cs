using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2Cpp;
using Il2CppSiNiSistar2;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.Damage;
using Il2CppSiNiSistar2.Obj;
using Sanctum.Status;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace Sanctum.Game
{
    internal sealed partial class Arena
    {
        internal sealed class Template
        {
            public int Id;
            public string Key, Name, Issue = "", Scene, ObjectName, ActorType;
            public EnemyID Enemy;
            public GameObject Root;
            public int ComponentIndex;
            public EnemyObject Source;
            public bool Local;
            public string Origin
            {
                get
                {
                    return Local ? "当前场景" : "物种库";
                }
            }
        }

        internal readonly List<Template> Templates = new List<Template>();
        internal string Session { get; private set; } = Guid.NewGuid().ToString("N");
        internal string Message { get; private set; } = "";
        internal string SceneName { get; private set; } = "";

        internal bool Armed
        {
            get
            {
                return armed != null;
            }
        }

        Template armed;
        int batchSize = 1;
        Vector3[] pendingPoints;
        ArenaVictim hero;
        GameObject library;
        GUIStyle placementStyle;
        Font placementFont;
        bool collecting;
        float nextScan, expires;
        bool catalogued, cursorOwned, wasVisible;
        CursorLockMode previousLock;
        int nextId = 1;
        readonly List<GameObject> holders = new List<GameObject>();
        static bool Playable()
        {
            return ManagerList.HasDoneSceneSetUp && !ManagerList.IsForbiddenManagerAccessState && ManagerList.Sequence != null && !ManagerList.Sequence.IsActiveChangeScene && ManagerList.Sequence.ActvieSceneID != SceneID.TitleMenu && ManagerList.Sequence.ActvieSceneID != SceneID.None && ManagerList.Object != null && ManagerList.Object.Lelia != null;
        }

        internal bool Refresh(bool force = false)
        {
            if (!Playable())
                return false;
            collecting = true;
            SceneName = ManagerList.Sequence.ActvieSceneID.ToString();
            if (!force && catalogued && Time.realtimeSinceStartup < nextScan)
                return true;
            nextScan = Time.realtimeSinceStartup + 5;
            if (library == null)
            {
                library = new GameObject("SanctumArena-Library");
                library.SetActive(false);
                UObj.DontDestroyOnLoad(library);
            }

            EnsureIndex();
            foreach (var t in Templates) t.Local = false;
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(SceneName);
            if (scene.IsValid() && scene.isLoaded) CaptureScene(scene, true);

            catalogued = true;
            return true;
        }

        bool IsOurs(Transform t)
        {
            if (library != null && t.IsChildOf(library.transform))
                return true;
            foreach (var h in holders)
                if (h != null && t.IsChildOf(h.transform))
                    return true;
            return false;
        }

        internal void Reset()
        {
            Cancel();
            foreach (var u in Units)
            {
                try
                {
                    u.Remove();
                }
                catch (Exception ex)
                {
                    MelonLoader.MelonLogger.Warning("清理召唤个体：" + ex.Message);
                }
            }

            Units.Clear();
            hero = null;
            foreach (var h in holders)
                if (h != null)
                    UObj.Destroy(h);
            holders.Clear();
            foreach (var t in Templates)
                t.Local = false;
            catalogued = false;
            nextScan = 0;
            Session = Guid.NewGuid().ToString("N");
            SceneName = "";
            Message = "";
        }

        internal void Shutdown()
        {
            Reset();
            if (library != null)
                UObj.Destroy(library);
            if (placementFont != null)
                UObj.Destroy(placementFont);
            library = null;
            Templates.Clear();
            collecting = false;
        }

        internal void Cancel()
        {
            armed = null;
            pendingPoints = null;
            if (cursorOwned && Application.isFocused)
            {
                Cursor.lockState = previousLock;
                Cursor.visible = wasVisible;
                cursorOwned = false;
            }
        }

        internal void Arm(int id, int count = 1)
        {
            var t = Templates.Find(x => x.Id == id);
            if (t == null || !Refresh())
                throw new InvalidOperationException("场景已改变，请刷新");
            if (t.Issue.Length != 0)
                throw new InvalidOperationException(t.Issue);
            if (!ArenaRules.Fits(Units.Count, count))
                throw new InvalidOperationException("场内剩余 " + (ArenaRules.Capacity - Units.Count) + " 个位置，请调整数量");
            pendingPoints = null;
            batchSize = count;
            if (loading != null && loading != t && t.Source == null) throw new InvalidOperationException("正在读取其他物种，请稍候");
            armed = t;
            expires = Time.realtimeSinceStartup + 60;
            Message = "左键放置 " + count + " 只，右键取消";
            if (t.Source == null && loading == null) BeginLoad(t);
        }

        internal void Place(float x, float y)
        {
            if (!Playable() || armed == null)
                throw new InvalidOperationException("请先选择召唤模板");
            if (float.IsNaN(x) || float.IsNaN(y) || x < 0 || x > 1 || y < 0 || y > 1)
                throw new InvalidOperationException("落点超出游戏画面");
            if (pendingPoints != null) return;
            var cam = ManagerList.Camera.MainCamera;
            if (cam == null)
                throw new InvalidOperationException("场景相机未就绪");
            var pixel = new Vector3(x * Screen.width, y * Screen.height, 0);
            if (!cam.pixelRect.Contains(new Vector2(pixel.x, pixel.y)))
                throw new InvalidOperationException("请点击游戏相机画面内的位置");
            var ray = cam.ScreenPointToRay(pixel);
            var player = ManagerList.Object.Lelia;
            float z = player.Position.z;
            if (Math.Abs(ray.direction.z) < .001f)
                throw new InvalidOperationException("相机无法定位当前战斗平面");
            float distance = (z - ray.origin.z) / ray.direction.z;
            if (distance < 0)
                throw new InvalidOperationException("落点在相机后方");
            var point = ray.GetPoint(distance);
            var ground = player.ActorHandler == null ? null : player.ActorHandler.GroundCollider3D;
            if (ground == null)
                throw new InvalidOperationException("请等待角色着地后再选落点");
            if (!ArenaRules.Fits(Units.Count, batchSize))
                throw new InvalidOperationException("剩余位置不足，请重新选择数量");
            var points = new Vector3[batchSize];
            for (int i = 0; i < points.Length; i++)
            {
                var slot = point + Vector3.right * ArenaRules.Offset(i, points.Length);
                if (!Physics.Raycast(slot + Vector3.up * 1.3f, Vector3.down, out RaycastHit hit, 4f, 1 << ground.gameObject.layer, QueryTriggerInteraction.Ignore) || hit.normal.y < .45f)
                    throw new InvalidOperationException("整批落点需要连续的可站立地面，请重新点地");
                points[i] = hit.point;
            }
            if (armed.Source == null)
            {
                pendingPoints = points;
                Message = "已选定落点，正在读取物种；右键可取消";
                return;
            }
            PlaceBatch(points);
        }

        void PlaceBatch(Vector3[] points)
        {
            if (!Playable() || !ArenaRules.Fits(Units.Count, points.Length))
                throw new InvalidOperationException("场景或剩余位置已改变，请重新选点");
            var t = armed;
            int start = Units.Count;
            try
            {
                foreach (var pos in points) Spawn(t, pos);
            }
            catch
            {
                while (Units.Count > start) Order(Units[Units.Count-1].Id, 0, "REMOVE", false);
                Cancel();
                throw;
            }
            Cancel();
            Message = "已放置 " + points.Length + " 只 " + t.Name;
        }

        void Spawn(Template t, Vector3 point)
        {
            var holder = new GameObject("SanctumArena");
            holder.SetActive(false);
            try
            {
                var unit = new ArenaFighter(nextId++, t.Name, t.Root, t.ComponentIndex, t.Source, holder, point);
                holders.Add(holder);
                Units.Add(unit);
                Message = "已召唤 #" + unit.Id + " " + t.Name;
            }
            catch (Exception ex)
            {
                UObj.Destroy(holder);
                Message = "当前物种放置失败：" + ex.GetBaseException().Message;
                throw;
            }
        }

        internal void Order(int a, int b, string act, bool native)
        {
            var unit = Units.Find(x => x.Id == a);
            if (unit == null)
                throw new InvalidOperationException("请先选择召唤个体");
            if (act == "WAIT")
            {
                unit.Stop();
                unit.Last = "待命";
                Message = "#" + a + " 待命";
                return;
            }

            if (act == "REMOVE")
            {
                foreach (var u in Units)
                    if (u.Target == a)
                        u.Stop();
                int ix = Units.IndexOf(unit);
                unit.Remove();
                UObj.Destroy(holders[ix]);
                holders.RemoveAt(ix);
                Units.RemoveAt(ix);
                Message = "已移除 #" + a;
                return;
            }

            if (b == ArenaRules.PlayerId)
            {
                var player = PlayerTravel.Player();
                if (act != "ATTACK" || player == null || player.HP == null || player.HP.Current <= 0 || unit.Life <= 0)
                    throw new InvalidOperationException("主角只能作为存活的单向攻击目标");
                if (native && !unit.HasNative) throw new InvalidOperationException("该个体没有可用的原生招式");
                if (hero == null || hero.Player != player) hero = new ArenaVictim(player);
                try { unit.Order(hero, native); } catch { unit.Stop(); throw; }
                Message = "#" + a + " → 主角";
                return;
            }
            var foe = Units.Find(x => x.Id == b);
            if (foe == null || foe == unit || unit.Life <= 0 || foe.Life <= 0)
                throw new InvalidOperationException("请选择两只不同且存活的怪物");
            if (act != "ATTACK" && act != "DUEL")
                throw new InvalidOperationException("未知行动");
            if (native && (!unit.HasNative || (act == "DUEL" && !foe.HasNative)))
                throw new InvalidOperationException("所选攻击方没有可用的原生攻击判定，请选其他怪物或自定义模式");
            try
            {
                unit.Order(foe.AsVictim, native);
                if (act == "DUEL")
                    foe.Order(unit.AsVictim, native);
            }
            catch
            {
                unit.Stop();
                if (act == "DUEL")
                    foe.Stop();
                throw;
            }

            Message = (native ? "原生招式" : "自定义对战") + "  #" + a + (act == "DUEL" ? " ↔ " : " → ") + "#" + b;
        }

        void TickPlayer(ArenaFighter unit, float now, float dt)
        {
            if (hero == null || hero.Player == null || ManagerList.Object.Lelia != hero.Player || unit.Root == null) unit.Stop();
            else unit.Tick(hero, now, dt);
        }

        internal void Tick()
        {
            TickLibrary();
            if (!Armed && cursorOwned && Application.isFocused)
                CancelCursor();
            if (collecting && !catalogued && Time.realtimeSinceStartup >= nextScan)
            {
                nextScan = Time.realtimeSinceStartup + 1;
                try
                {
                    Refresh();
                }
                catch (Exception ex)
                {
                    Message = ex.GetBaseException().Message;
                }
            }

            if (armed == null && Units.Count == 0)
                return;
            if (!Playable())
            {
                if (armed != null)
                    Cancel();
                return;
            }

            try
            {
                if (armed != null && Time.realtimeSinceStartup >= expires)
                {
                    Cancel();
                    Message = "选点已超时";
                }

                if (armed != null && Application.isFocused)
                {
                    if (!cursorOwned)
                    {
                        previousLock = Cursor.lockState;
                        wasVisible = Cursor.visible;
                        cursorOwned = true;
                    }

                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                AdvanceFighters(Time.deltaTime);
            }
            catch (Exception ex)
            {
                Message = ex.GetBaseException().Message;
            }
        }

        void CancelCursor()
        {
            Cursor.lockState = previousLock;
            Cursor.visible = wasVisible;
            cursorOwned = false;
        }

        internal void DrawPlacement()
        {
            if (armed == null && Units.Count == 0)
                return;
            if (placementStyle == null)
            {
                placementStyle = new GUIStyle(GUI.skin.box);
                placementFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei UI", 16);
                if (placementFont != null)
                    placementStyle.font = placementFont;
                placementStyle.alignment = TextAnchor.MiddleCenter;
            }

            float scale = Mathf.Clamp(Screen.height / 850f, .75f, 2f);
            placementStyle.fontSize = Mathf.RoundToInt(14 * scale);
            if (Event.current.type == EventType.Repaint && Units.Count > 0 && ManagerList.Camera != null)
            {
                var cam = ManagerList.Camera.MainCamera;
                if (cam != null)
                    foreach (var unit in Units)
                    {
                        if (unit.Root == null)
                            continue;
                        var pixel = cam.WorldToScreenPoint(unit.Position + Vector3.up * .7f);
                        if (pixel.z <= 0 || !cam.pixelRect.Contains(new Vector2(pixel.x, pixel.y)))
                            continue;
                        GUI.Box(new Rect(pixel.x - 46 * scale, Screen.height - pixel.y - 22 * scale, 92 * scale, 22 * scale), "#" + unit.Id + "   " + unit.Life + "/" + unit.Max, placementStyle);
                    }
            }

            if (armed == null)
                return;
            GUI.Box(new Rect(12, 12, Math.Min(620 * scale, Screen.width - 24), 34 * scale), armed.Name + "  ·  " + Message, placementStyle);
            var ev = Event.current;
            if (ConsumePlacement(ev.type, ev.button, ev.mousePosition))
                ev.Use();
        }

        internal bool ConsumePlacement(EventType type, int button, Vector2 pos)
        {
            if (armed == null || type != EventType.MouseDown)
                return false;
            if (button == 1)
            {
                Cancel();
                Message = "已取消选点";
                return true;
            }

            if (button != 0)
                return false;
            try
            {
                Place(pos.x / Screen.width, 1f - pos.y / Screen.height);
            }
            catch (Exception ex)
            {
                Message = ex.GetBaseException().Message;
            }

            return true;
        }

        internal string Handle(string[] p)
        {
            try
            {
                if (!Refresh())
                    return Header("WAIT", "请先进入可操作的游戏场景");
                if (p.Length == 3 && p[2] == "GET")
                    return Snapshot();
                if (p.Length < 4 || p[3] != Session)
                    return Header("ERROR", "场景已切换，请重新选择");
                int a, b;
                float x, y;
                if (p[2] == "ARM" && p.Length == 5 && int.TryParse(p[4], out a))
                    Arm(a);
                else if (p[2] == "ARM" && p.Length == 6 && int.TryParse(p[4], out a) && int.TryParse(p[5], out b))
                    Arm(a, b);
                else if (p[2] == "CANCEL" && p.Length == 4)
                {
                    Cancel();
                    Message = "已取消";
                }
                else if (p[2] == "POINT" && p.Length == 6 && float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out x) && float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                    Place(x, y);
                else if (p[2] == "ORDER" && p.Length == 8 && int.TryParse(p[4], out a) && int.TryParse(p[5], out b) && (p[7] == "N" || p[7] == "C"))
                    Order(a, b, p[6], p[7] == "N");
                else
                    return Header("ERROR", "无效的斗蛐蛐请求");
                return Snapshot();
            }
            catch (Exception ex)
            {
                Message = ex.GetBaseException().Message;
                return Header("ERROR", Message);
            }
        }

        string Header(string status, string text)
        {
            return string.Join("\t", Protocol.Version, "ARENA", status, Session, Protocol.Enc(SceneName), Protocol.Enc(text), Armed ? "1" : "0");
        }

        string Snapshot()
        {
            var s = new StringBuilder(Header("OK", Message));
            foreach (var t in Templates)
                s.Append('\n').Append(string.Join("\t", "P", t.Id.ToString(), Protocol.Enc(t.Name), t.Origin, Protocol.Enc(t.Issue)));
            foreach (var u in Units)
                s.Append('\n').Append(string.Join("\t", "U", u.Id.ToString(), Protocol.Enc(u.Name), u.Life.ToString(), u.Max.ToString(), u.Target.ToString(), u.Native ? "N" : "C", u.Hits.ToString(), Protocol.Enc(u.Last), Protocol.Enc(u.NativeMove), u.HasNative ? "1" : "0"));
            return s.ToString();
        }
    }
}

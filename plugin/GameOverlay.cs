using System;
using System.Linq;
using MelonLoader;
using Sanctum.Status;
using UnityEngine;

namespace Sanctum.Game
{
    internal sealed class GameOverlay
    {
        const float Ball = 48f, Width = 434f, Height = 456f;
        const int PerPage = 6;
        static readonly Color Panel = new Color(.088f, .073f, .119f, .98f), Surface = new Color(.16f, .135f, .21f, .98f);
        static readonly Color Violet = new Color(.37f, .275f, .53f, 1f), Light = new Color(.94f, .92f, .98f), Muted = new Color(.70f, .66f, .77f);
        static readonly Color Gold = new Color(.91f, .77f, .53f);
        readonly StatusMod mod;
        readonly OverlayPause pause = new OverlayPause();
        readonly OverlaySession lease;
        GUIStyle textStyle;
        Font font;
        GUIStyle solidStyle, discStyle;
        Texture2D disc;
        bool expanded, showStates, showArena, showTravel, capturedCursor, previousVisible, dragging, moved;
        CursorLockMode previousLock;
        float nx = .975f, ny = .35f, nextRead;
        Vector2 down, grab;
        readonly StatusSearch search = new StatusSearch();
        Entry[] rows;
        string key = "", note = "", query = "";
        int filter, page, dangerLevel, arenaType, arenaA, arenaB=1;
        bool arenaNative=true, pickSpecies;
        int quantity = 1, speciesPage;
        string speciesQuery = "";
        string dangerSession = "";
        Entry selectedRisk;
        internal GameOverlay(StatusMod mod)
        {
            this.mod = mod;
            lease = new OverlaySession(Disable);
        }

        internal string Pulse(string[] parts)
        {
            return lease.Pulse(parts, expanded, pause.Held);
        }

        internal void Shutdown()
        {
            lease.Stop();
            if (font != null)
                UnityEngine.Object.Destroy(font);
            if (disc != null)
                UnityEngine.Object.Destroy(disc);
        }

        void Disable()
        {
            try
            {
                Collapse();
            }
            finally
            {
                RestoreCursorIfFocused();
            }
        }

        void RestoreCursorIfFocused()
        {
            if (!capturedCursor || !Application.isFocused)
                return;
            if (Cursor.lockState != previousLock)
                Cursor.lockState = previousLock;
            if (Cursor.visible != previousVisible)
                Cursor.visible = previousVisible;
            capturedCursor = false;
        }

        internal void Collapse()
        {
            expanded = false;
            dragging = false;
            selectedRisk = null;
            rows = null;
            key = "";
            nextRead = 0;
            pause.Release();
        }

        internal void Tick()
        {
            try
            {
                lease.Tick();
                if (!lease.Enabled)
                {
                    RestoreCursorIfFocused();
                    return;
                }

                if (Application.isFocused)
                {
                    if (!capturedCursor)
                    {
                        previousVisible = Cursor.visible;
                        previousLock = Cursor.lockState;
                        capturedCursor = true;
                    }

                    if (Cursor.lockState != CursorLockMode.None)
                        Cursor.lockState = CursorLockMode.None;
                    if (!Cursor.visible)
                        Cursor.visible = true;
                }
                else
                    dragging = false;
                if (!expanded)
                    return;
                if (showStates && Time.realtimeSinceStartup >= nextRead)
                {
                    var old = key;
                    rows = mod.OverlayRows(out key);
                    if (old != key)
                        selectedRisk = null;
                    nextRead = Time.realtimeSinceStartup + .40f;
                }

                bool playable = mod.CanConfigure();
                if (!playable && pause.Held)
                {
                    Collapse();
                    return;
                }

                if (lease.AutoPause && playable && !pause.Held)
                    pause.Acquire();
                if (pause.Held)
                    pause.Maintain();
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        }

        void Fail(Exception ex)
        {
            // Release our clock before reporting any render/runtime error.
            try
            {
                lease.ReturnToDesktop("悬浮窗已关闭：" + ex.GetBaseException().Message);
            }
            finally
            {
                MelonLogger.Warning("悬浮窗已关闭：" + ex.ToString());
            }
        }

        void ToggleMenu()
        {
            if (expanded)
            {
                Collapse();
                return;
            }

            note = "";
            page = 0;
            expanded = true;
            if (lease.AutoPause && mod.CanConfigure())
                pause.Acquire();
        }

        internal void Draw()
        {
            if (!lease.Enabled)
                return;
            var matrix = GUI.matrix;
            var depth = GUI.depth;
            var previousColor = GUI.color;
            try
            {
                if (textStyle == null)
                {
                    BuildBrushes();
                    font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei UI", 18);
                    textStyle = new GUIStyle(GUI.skin.label);
                    if (font != null)
                        textStyle.font = font;
                    textStyle.padding = new RectOffset(2, 2, 0, 0);
                    textStyle.clipping = TextClipping.Clip;
                }

                float zoom = Math.Min(Math.Max(.65f, Math.Min(2f, Screen.height / 850f)), Math.Min(Screen.width / (Width + 20), Screen.height / (Height + 20)));
                if (zoom <= 0)
                    return;
                GUI.matrix = Matrix4x4.Scale(new Vector3(zoom, zoom, 1));
                GUI.color = Color.white;
                GUI.depth = -10000;
                float w = Screen.width / zoom, h = Screen.height / zoom;
                var ball = new Rect(8 + nx * (w - Ball - 16), 8 + ny * (h - Ball - 16), Ball, Ball);
                float x = ball.x - Width - 9;
                if (x < 6)
                    x = ball.xMax + 9;
                var box = new Rect(Mathf.Clamp(x, 6, w - Width - 6), Mathf.Clamp(ball.y - 8, 6, h - Height - 6), Width, Height);
                // On very narrow displays the menu takes precedence over an overlapping ball.
                bool overlap = expanded && box.Overlaps(ball);
                if (!overlap)
                    DrawBall(ball, w, h);
                if (expanded)
                    DrawMenu(box);
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.depth = depth;
                GUI.color = previousColor;
            }
        }

        void DrawBall(Rect r, float w, float h)
        {
            var ev = Event.current;
            var pos = ev.mousePosition;
            int control = GUIUtility.GetControlID(0x534e, FocusType.Passive, r);
            if (ev.type == EventType.MouseDown && ev.button == 0 && (pos - r.center).sqrMagnitude <= Ball * Ball / 4)
            {
                GUIUtility.hotControl = control;
                dragging = true;
                moved = false;
                down = pos;
                grab = pos - r.position;
                ev.Use();
            }
            else if (dragging && GUIUtility.hotControl == control && ev.type == EventType.MouseDrag)
            {
                if ((pos - down).sqrMagnitude > 16)
                    moved = true;
                if (moved)
                {
                    nx = Mathf.Clamp01((pos.x - grab.x - 8) / Math.Max(1, w - Ball - 16));
                    ny = Mathf.Clamp01((pos.y - grab.y - 8) / Math.Max(1, h - Ball - 16));
                }

                ev.Use();
            }
            else if (dragging && GUIUtility.hotControl == control && ev.type == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                dragging = false;
                ev.Use();
                if (!moved)
                {
                    FeedbackSound.Play(!expanded);
                    ToggleMenu();
                }
            }

            Fill(r, expanded ? Gold : Muted, 24);
            Fill(new Rect(r.x + 2, r.y + 2, Ball - 4, Ball - 4), Panel, 22);
            Text(r, expanded ? "−" : "✦", 26, expanded ? Gold : Light, TextAnchor.MiddleCenter);
        }

        void BuildBrushes()
        {
            solidStyle = new GUIStyle();
            solidStyle.normal.background = Texture2D.whiteTexture;
            disc = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float dx = x - 31.5f, dy = y - 31.5f;
                    float a = Mathf.Clamp01(32f - (float)Math.Sqrt(dx * dx + dy * dy));
                    disc.SetPixel(x, y, new Color(1, 1, 1, a));
                }

            disc.Apply(false, true);
            discStyle = new GUIStyle();
            discStyle.normal.background = disc;
        }

        void Fill(Rect r, Color c, float radius = 3)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            var tint = GUI.color;
            try
            {
                GUI.color = c;
                GUI.Box(r, GUIContent.none, radius > 12 ? discStyle : solidStyle);
            }
            finally
            {
                GUI.color = tint;
            }
        }

        void Text(Rect r, string s, int size, Color c, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            textStyle.fontSize = size;
            textStyle.alignment = align;
            textStyle.wordWrap = wrap;
            textStyle.normal.textColor = c;
            GUI.Label(r, s, textStyle);
        }

        bool Button(Rect r, string s, bool active = false, bool enabled = true, bool soundOn = true)
        {
            Fill(r, enabled ? (active ? Violet : Surface) : Panel);
            Text(r, s, 14, enabled ? Light : Muted, TextAnchor.MiddleCenter);
            if (!enabled || !GUI.Button(r, GUIContent.none, GUIStyle.none)) return false;
            FeedbackSound.Play(soundOn);
            return true;
        }

        void DrawMenu(Rect box)
        {
            Fill(box, Panel, 9);
            GUI.BeginGroup(box);
            try
            {
                Text(new Rect(14, 8, 245, 29), "修改器", 21, Light);
                Text(new Rect(16, 39, 285, 19), pause.Held ? "游戏已暂停" : (rows == null && !mod.CanConfigure() ? "等待进入存档" : "游戏运行中"), 13, pause.Held ? Gold : Muted);
                if (Button(new Rect(368, 13, 50, 30), "收起"))
                {
                    Collapse();
                    return;
                }

                if (Button(new Rect(16, 66, 188, 30), lease.AutoPause ? "✓  展开时自动暂停" : "展开时自动暂停", lease.AutoPause, soundOn: !lease.AutoPause))
                {
                    lease.AutoPause = !lease.AutoPause;
                    if (!lease.AutoPause)
                        pause.Release();
                    else if (mod.CanConfigure())
                        pause.Acquire();
                }

                if (Button(new Rect(284, 66, 134, 30), "返回修改器"))
                {
                    lease.ReturnToDesktop();
                    return;
                }

                if (Button(new Rect(16, 106, 96, 30), "常用功能", !showStates && !showArena && !showTravel))
                {
                    showTravel = false;
                    showArena = false;
                    showStates = false;
                    selectedRisk = null;
                    note = "";
                }

                if (Button(new Rect(117, 106, 96, 30), "异常状态", showStates))
                {
                    showTravel = false;
                    showArena = false;
                    showStates = true;
                    nextRead = 0;
                    note = "";
                }

                if (Button(new Rect(218,106,90,30),"斗蛐蛐",showArena)){showArena=true;showTravel=showStates=false;selectedRisk=null;note="";}
                if (Button(new Rect(313,106,105,30),"移动与传送",showTravel)){showTravel=true;showArena=showStates=false;selectedRisk=null;note="";}
                if (showTravel) DrawTravel();
                else if(showArena) DrawArena();
                else if (showStates)
                    DrawStates();
                else
                    DrawCommon();
                Text(new Rect(16, 410, Width - 32, 40), note, 12, Gold, TextAnchor.MiddleLeft, true);
                if (Event.current.isMouse && new Rect(0, 0, Width, Height).Contains(Event.current.mousePosition))
                    Event.current.Use();
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        int PickArenaRow(int index,int count,float y,string label,Func<int,string> item)
        {
            index=Math.Max(0,Math.Min(index,count-1));
            Text(new Rect(16,y,66,29),label,14,Muted);
            if(Button(new Rect(83,y,30,29),"‹",false,count>1))index=(index+count-1)%count;
            Text(new Rect(118,y,258,29),count==0?"—":item(index),14,Light,TextAnchor.MiddleCenter);
            if(Button(new Rect(382,y,35,29),"›",false,count>1))index=(index+1)%count;
            return index;
        }
        void DrawArena()
        {
            var arena=mod.Arena;
            try{
                if(!arena.Refresh()){Text(new Rect(16,155,400,40),"请先进入可操作的场景",15,Muted);return;}
                var types=arena.Templates;var units=arena.Units;
                if (pickSpecies) { DrawSpeciesMenu(arena); return; }
                arenaType = Math.Max(0, Math.Min(arenaType, types.Count - 1));
                if (Button(new Rect(16,146,402,30), types.Count == 0 ? "选择物种" : "选择物种   " + types[arenaType].Name, false, types.Count > 0)) pickSpecies = true;
                if (Button(new Rect(16,181,142,32),"在场景点选放置",true,types.Count>0 && types[arenaType].Issue.Length==0 && ArenaRules.Fits(units.Count,quantity))) {
                    arena.Arm(types[arenaType].Id, quantity); Collapse(); return;
                }
                if (Button(new Rect(166,181,35,32),"−",false,quantity>1)) quantity--;
                Text(new Rect(203,181,65,32), quantity+" 只",14,Light,TextAnchor.MiddleCenter);
                if (Button(new Rect(269,181,35,32),"+",false,quantity<ArenaRules.Capacity)) quantity++;
                Text(new Rect(311,181,106,32),"空位 "+(ArenaRules.Capacity-units.Count),14,Muted);
                arenaA=PickArenaRow(arenaA,units.Count,224,"行动方",i=>"#"+units[i].Id+"  "+units[i].Name+"    HP "+units[i].Life);
                arenaB=PickArenaRow(arenaB,units.Count+1,259,"对手",i=>i==units.Count?"主角":"#"+units[i].Id+"  "+units[i].Name+"    HP "+units[i].Life);
                if(Button(new Rect(16,299,190,31),"原生招式",arenaNative))arenaNative=true;
                if(Button(new Rect(214,299,204,31),"自定义对战",!arenaNative))arenaNative=false;
                var a=units.Count==0?null:units[arenaA];bool player=arenaB==units.Count;var b=player?null:units[arenaB];
                bool ok=a!=null&&b!=a&&a.Life>0&&(player||b.Life>0)&&(!arenaNative||a.HasNative);
                if(Button(new Rect(16,340,77,32),"待命",false,a!=null))arena.Order(a.Id,0,"WAIT",arenaNative);
                if(Button(new Rect(100,340,95,32),"攻击对手",false,ok))arena.Order(a.Id,player?ArenaRules.PlayerId:b.Id,"ATTACK",arenaNative);
                if(Button(new Rect(202,340,105,32),"双方互攻",true,ok&&!player&&(!arenaNative||b.HasNative)))arena.Order(a.Id,b.Id,"DUEL",arenaNative);
                if(Button(new Rect(314,340,104,32),"移除个体",false,a!=null))arena.Order(a.Id,0,"REMOVE",arenaNative);
                Text(new Rect(16,375,403,29),a==null?"":a.NativeMove+"   "+a.Last,13,Muted);
                note=arena.Message;
            }catch(Exception ex){note=ex.GetBaseException().Message;}
        }
        void DrawSpeciesMenu(Arena arena)
        {
            Text(new Rect(16,145,46,29),"搜索",14,Muted);
            string next = GUI.TextField(new Rect(64,145,250,29), speciesQuery, 48);
            if (next != speciesQuery) { speciesQuery = next; speciesPage = 0; }
            if (Button(new Rect(322,145,96,29),"返回")) { pickSpecies = false; return; }
            var types = arena.Templates;
            var visible = types.Where(t => t.Name.IndexOf(speciesQuery.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToList();
            int last = Math.Max(0,(visible.Count-1)/6);
            speciesPage = Math.Min(speciesPage,last);
            for (int i=0; i<6 && speciesPage*6+i<visible.Count; i++)
            {
                var t = visible[speciesPage*6+i];
                if (Button(new Rect(16,180+i*30,402,28),t.Name,arenaType==types.IndexOf(t)))
                { arenaType=types.IndexOf(t); pickSpecies=false; note=t.Issue; return; }
            }
            if (Button(new Rect(16,366,86,30),"上一页",false,speciesPage>0)) speciesPage--;
            Text(new Rect(104,366,221,30),visible.Count+" 项  ·  "+(speciesPage+1)+"/"+(last+1),14,Muted,TextAnchor.MiddleCenter);
            if (Button(new Rect(332,366,86,30),"下一页",false,speciesPage<last)) speciesPage++;
        }
        void DrawTravel()
        {
            var travel = mod.Travel;
            bool usable = mod.CanConfigure();
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    float y = 145 + 36 * i, value = i == 0 ? travel.Speed : travel.Height;
                    Text(new Rect(20, y, 220, 34), (i == 0 ? "移动速度   " : "跳跃高度   ") + value.ToString("0.##") + " ×", 16, Light);
                    float next = value;
                    if (Button(new Rect(258, y, 70, 32), "−", false, usable && value > .25f)) next = Mathf.Max(.25f, value - .25f);
                    if (Button(new Rect(340, y, 70, 32), "+", false, usable && value < 5)) next = Mathf.Min(5, value + .25f);
                    if (next != value) travel.Configure(i == 0 ? next : travel.Speed, i == 1 ? next : travel.Height, travel.Map.Enabled);
                }
                if (Button(new Rect(18, 221, 230, 32), "地图点选传送   " + (travel.Map.Enabled ? "开" : "关"), travel.Map.Enabled, usable, !travel.Map.Enabled))
                    travel.Configure(travel.Speed, travel.Height, !travel.Map.Enabled);
                if (Button(new Rect(258, 221, 152, 32), "还原两个倍率", false, usable))
                    travel.Configure(1, 1, travel.Map.Enabled);
                AssistButton(new Rect(18, 265, 190, 32), "飞行", Assist.Flight, usable);
                AssistButton(new Rect(216, 265, 194, 32), "连续攻击（无后摇）", Assist.Repeat, usable);
                AssistButton(new Rect(18, 304, 190, 32), "自动瞄准", Assist.Aim, usable);
                AssistButton(new Rect(216, 304, 194, 32), "自动攻击", Assist.Attack, usable);
                AssistButton(new Rect(18, 343, 190, 32), "自动预瞄", Assist.Lead, usable);
                Text(new Rect(216, 343, 195, 32), "魔箭提前瞄准移动目标", 13, Muted);
                Text(new Rect(20, 378, 395, 28), "方向键或摇杆控制飞行；按住普攻连续挥击。", 13, Muted);
                note = travel.Actions.Issue.Length == 0 ? travel.Map.Message : travel.Actions.Issue;
            }
            catch (Exception ex) { note = ex.GetBaseException().Message; }
        }

        void AssistButton(Rect rect, string name, Assist flag, bool usable)
        {
            var actions = mod.Travel.Actions;
            bool on = (actions.Modes & flag) != 0;
            if (Button(rect, name + (on ? "  开" : "  关"), on, usable, !on)) actions.Set(actions.Modes ^ flag);
        }

        void DrawCommon()
        {
            bool usable = mod.CanConfigure() && !lease.WaitingForAction;
            string[] titles =
            {
                "锁定生命",
                "锁定魔力",
                "锁定污秽",
                "净化污秽",
                "一击必杀"
            };
            for (int i = 0; i < titles.Length; i++)
            {
                float y = 150 + i * 48;
                Fill(new Rect(16, y, 402, 41), Surface);
                Text(new Rect(27, y, 239, 41), titles[i], 16, Light);
                bool on = (lease.Flags & (1 << i)) != 0;
                string label = i == 3 ? "净化" : on ? "已开启" : "开启";
                if (Button(new Rect(327, y + 5, 80, 31), label, on && i != 3, usable, i == 3 || !on))
                {
                    lease.Queue(i == 3 ? "4" : (i + 1).ToString() + (on ? "-" : "+"));
                    note = "";
                }
            }
        }

        void DrawStates()
        {
            if (selectedRisk != null)
            {
                Text(new Rect(20, 161, 394, 42), selectedRisk.Name, 18, Gold);
                Text(new Rect(20, 207, 390, 88), selectedRisk.Risk, 15, Light, TextAnchor.UpperLeft, true);
                if (Button(new Rect(20, 315, 132, 35), "取消"))
                    selectedRisk = null;
                else if (Button(new Rect(164, 315, 145, 35), "确认开启", true))
                {
                    var row = selectedRisk;
                    selectedRisk = null;
                    Apply(dangerSession, row, dangerLevel, true);
                }

                return;
            }

            var field = new Rect(16, 147, 250, 29);
            GUI.SetNextControlName("orb-search");
            string q = GUI.TextField(field, query, 40);
            if (q != query)
            {
                query = q;
                page = 0;
            }

            if (query.Length == 0 && GUI.GetNameOfFocusedControl() != "orb-search")
                Text(new Rect(field.x + 5, field.y, field.width - 10, field.height), "名称或 ID", 13, Muted);
            string[] filters =
            {
                "全部",
                "已开启",
                "有风险"
            };
            if (Button(new Rect(272, 147, 146, 29), filters[filter] + "  ▾"))
            {
                filter = (filter + 1) % 3;
                page = 0;
            }

            if (rows == null)
            {
                Text(new Rect(16, 190, 400, 40), "等待状态数据", 15, Muted);
                return;
            }

            var items = search.Select(rows, filter, query);
            int pages = Math.Max(1, (items.Length + PerPage - 1) / PerPage);
            page = Math.Min(page, pages - 1);
            if (items.Length == 0)
                Text(new Rect(16, 190, 400, 40), "没有匹配的状态", 15, Muted);
            for (int i = 0; i < PerPage && page * PerPage + i < items.Length; i++)
            {
                var r = items[page * PerPage + i];
                float y = 183 + i * 31;
                Text(new Rect(16, y, 166, 28), r.Name, 14, r.Risk.Length > 0 ? Gold : Light);
                Text(new Rect(183, y, 63, 28), r.Error.Length > 0 ? (r.Level < 0 ? "不可用" : "待加载") : (r.Level > 0 ? "Lv" + r.Level : "关闭"), 13, Muted);
                bool ok = r.Level >= 0 && r.Error.Length == 0;
                int up = r.Levels.FirstOrDefault(v => v > r.Level);
                int lower = r.Levels.Where(v => v < r.Level).DefaultIfEmpty(0).Max();
                if (Button(new Rect(245, y, 64, 26), r.Level > 0 ? "关闭" : "开启", r.Level > 0, ok && (r.Level > 0 || r.Levels.Length > 0), r.Level == 0))
                    Choose(r, r.Level > 0 ? 0 : r.Levels[0]);
                if (Button(new Rect(314, y, 46, 26), "−", false, ok && r.Level > 0, lower > 0))
                    Choose(r, lower);
                if (Button(new Rect(365, y, 53, 26), "+", false, ok && up > 0))
                    Choose(r, up);
            }

            if (Button(new Rect(16, 377, 71, 28), "上一页", false, page > 0))
                page--;
            Text(new Rect(90, 377, 250, 28), (page + 1) + " / " + pages + "    " + items.Length + " 项", 13, Muted, TextAnchor.MiddleCenter);
            if (Button(new Rect(347, 377, 71, 28), "下一页", false, page + 1 < pages))
                page++;
        }

        void Choose(Entry row, int target)
        {
            if (row.Level == 0 && target > 0 && row.Risk.Length > 0)
            {
                selectedRisk = row;
                dangerSession = key;
                dangerLevel = target;
                note = "";
                return;
            }

            Apply(key, row, target, false);
        }

        void Apply(string session, Entry row, int target, bool confirmed)
        {
            try
            {
                note = mod.OverlaySet(session, row, target, confirmed);
            }
            catch (Exception ex)
            {
                note = ex.GetBaseException().Message;
            }

            nextRead = 0;
        }
    }
}

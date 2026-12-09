using System;
using System.Globalization;
using Il2Cpp;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.Obj;
using Sanctum.Status;
using UnityEngine;

namespace Sanctum.Game
{
    internal sealed class PlayerTravel
    {
        internal float Speed { get; private set; } = 1;
        internal float Height { get; private set; } = 1;
        internal readonly WorldMapTravel Map = new WorldMapTravel();
        internal readonly PlayerActions Actions = new PlayerActions();
        Lelia owner;
        Jump.JumpParam jump;
        float walk, run, launch;
        float appliedSpeed = 1, appliedHeight = 1;

        internal static Lelia Player()
        {
            if (!ManagerList.HasDoneSceneSetUp || ManagerList.IsForbiddenManagerAccessState ||
                ManagerList.Sequence == null || ManagerList.Sequence.IsActiveChangeScene || ManagerList.Object == null)
                return null;
            var scene = ManagerList.Sequence.ActvieSceneID;
            if (scene == SceneID.None || scene == SceneID.TitleMenu) return null;
            return ManagerList.Object.Lelia;
        }

        // Keep each actor's original numbers. If the game replaces a parameter or changes
        // its base value, use that new value for subsequent adjustments and restoration.
        static float Scale(float current, ref float original, float previous, float next)
        {
            if (previous == 1 || current != original * previous) original = current;
            return original * next;
        }

        void Bind(Lelia player)
        {
            var param = player != null && player.Jump != null ? player.Jump.Param : null;
            if (owner != player)
            {
                if (owner != null && appliedSpeed != 1)
                {
                    owner.m_SpeedWalk = Scale(owner.m_SpeedWalk, ref walk, appliedSpeed, 1);
                    owner.m_SpeedWalk2 = Scale(owner.m_SpeedWalk2, ref run, appliedSpeed, 1);
                }
                owner = player;
                appliedSpeed = 1;
            }
            if (jump?.Pointer != param?.Pointer)
            {
                if (jump != null && appliedHeight != 1)
                    jump.m_InitSpeed = Scale(jump.m_InitSpeed, ref launch, appliedHeight, 1);
                jump = param;
                appliedHeight = 1;
            }
        }

        void Apply(Lelia player)
        {
            Bind(player);
            if (owner == null) return;
            if (Speed != 1 || appliedSpeed != 1)
            {
                owner.m_SpeedWalk = Scale(owner.m_SpeedWalk, ref walk, appliedSpeed, Speed);
                owner.m_SpeedWalk2 = Scale(owner.m_SpeedWalk2, ref run, appliedSpeed, Speed);
                appliedSpeed = Speed;
            }
            if (jump != null && (Height != 1 || appliedHeight != 1))
            {
                float factor = Mathf.Sqrt(Height);
                jump.m_InitSpeed = Scale(jump.m_InitSpeed, ref launch, appliedHeight, factor);
                appliedHeight = factor;
            }
        }

        internal void Tick()
        {
            if (Speed != 1 || Height != 1 || appliedSpeed != 1 || appliedHeight != 1)
                Apply(Player());
            Map.Tick();
            Actions.Tick();
        }

        internal void ResetPlayer() { Actions.Detach(); Bind(null); }
        internal void Configure(float speed, float height, bool map)
        {
            var player = Player();
            if (player == null || player.Jump == null || player.Jump.Param == null)
                throw new InvalidOperationException("等待玩家角色准备好");
            if (!(speed >= .25f && speed <= 5 && height >= .25f && height <= 5))
                throw new ArgumentOutOfRangeException("倍率", "请输入 0.25 至 5 之间的倍率");
            Speed = speed;
            Height = height;
            Map.SetEnabled(map);
            Apply(player);
        }

        internal string Handle(string[] parts, string session, string scene)
        {
            var code = "OK";
            string op = parts.Length > 2 ? parts[2] : "";
            bool patch = op == "PATCH2" || op == "PATCH3";
            bool withLead = op == "GET3" || op == "SET3" || op == "RESET3" || op == "GETPATCH3" || op == "PATCH3";
            bool extended = patch || withLead || op == "GETPATCH" || op == "GET2" || op == "SET2" || op == "RESET2";
            var supported = withLead ? Assist.All : Assist.All & ~Assist.Lead;
            var message = extended && Actions.Issue.Length != 0 ? Actions.Issue : Map.Message;
            try
            {
                if (parts.Length == 4 && (op == "RESET2" || op == "RESET3") && parts[3] == session)
                {
                    Configure(1, 1, Map.Enabled);
                    message = "已还原两个倍率";
                }
                else if (parts.Length != 3 || (op != "GET" && op != "GET2" && op != "GET3" && op != "GETPATCH" && op != "GETPATCH3"))
                {
                    int expectedParts = patch ? 9 : extended ? 8 : 7;
                    if (parts.Length != expectedParts || (!patch && op != "SET" && op != "SET2" && op != "SET3") || parts[3] != session)
                        throw new InvalidOperationException("场景或存档已切换，请刷新后重试");
                    float speed, height;
                    if (!float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out speed) ||
                        !float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out height) ||
                        (parts[6] != "0" && parts[6] != "1")) throw new FormatException("移动设置无效");
                    int modes = (int)Actions.Modes;
                    if (extended && (!int.TryParse(parts[7], out modes) || (modes & ~(int)supported) != 0))
                        throw new FormatException("行动辅助开关无效");
                    bool map = parts[6] == "1";
                    if (patch)
                    {
                        int bits;
                        var allowedFields = withLead ? TravelFields.All : TravelFields.Legacy;
                        if (!int.TryParse(parts[8], out bits) || (bits & ~(int)allowedFields) != 0)
                            throw new FormatException("移动设置字段无效");
                        var changed = (TravelFields)bits;
                        if ((changed & TravelFields.Speed) == 0) speed = Speed;
                        if ((changed & TravelFields.Height) == 0) height = Height;
                        if ((changed & TravelFields.Map) == 0) map = Map.Enabled;
                        int mask = (int)changed.ToAssists();
                        modes = ((int)Actions.Modes & ~mask) | (modes & mask);
                    }
                    else if (extended)
                    {
                        modes |= (int)(Actions.Modes & ~supported);
                    }
                    Configure(speed, height, map);
                    if (extended && (!patch || modes != (int)Actions.Modes)) Actions.Set((Assist)modes);
                    message = "已应用移动设置";
                }
            }
            catch (Exception ex) { code = "REFUSED"; message = ex.Message; }
            return string.Join("\t", Protocol.Version, "TRAVEL", code, session, Protocol.Enc(scene),
                Speed.ToString(CultureInfo.InvariantCulture), Height.ToString(CultureInfo.InvariantCulture),
                Map.Enabled ? "1" : "0", Protocol.Enc(message)) +
                (extended ? "\t" + ((int)(Actions.Modes & supported)).ToString(CultureInfo.InvariantCulture) : "");
        }
    }
}

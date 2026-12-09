using System;
using System.Linq;
using Il2CppSiNiSistar2.Damage;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.Obj;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace Sanctum.Game
{
    internal sealed class ArenaFighter
    {
        internal readonly int Id;
        internal readonly string Name;
        internal readonly EnemyObject Actor;
        internal readonly GameObject Root;
        internal readonly bool SceneBound;
        readonly DamageSenderCollider[] senders;
        readonly ArenaNativeMove move;
        readonly DamageReceiverCollider[] receivers;
        readonly Animator animator;
        readonly string attack, idle, walk;
        float nextAction, nativeEnd;
        bool landed, needsReadback;
        int beforeHit, expectedOpponent;
        ArenaVictim reservedVictim;
        internal readonly ArenaVictim AsVictim;
        float expiry;
        string animation = "";
        internal int Target, Hits;
        internal bool Native;
        internal string Last = "";
        internal int Life
        {
            get
            {
                return Actor.HP.Current;
            }
        }

        internal int Max
        {
            get
            {
                return Actor.HP.Max;
            }
        }

        internal Vector3 Position
        {
            get
            {
                return SceneBound ? Actor.transform.position : Actor.Position;
            }
        }

        internal bool HasNative
        {
            get
            {
                return move.Ready;
            }
        }

        internal string NativeMove
        {
            get
            {
                return move.Fault.Length > 0 ? move.Fault : move.Name;
            }
        }

        internal ArenaFighter(int id, string name, GameObject templateRoot, int componentIndex, EnemyObject source, GameObject parent, Vector3 point)
        {
            Id = id;
            Name = name;
            Root = UObj.Instantiate(templateRoot, parent.transform, false);
            try
            {
                Root.name = "SanctumArena-" + id;
                Actor = Root.GetComponentsInChildren<EnemyObject>(true)[componentIndex];
                if (Actor == null)
                    throw new InvalidOperationException("模板没有敌人组件");
                // The staging root is inactive. Quarantine scene scripts and colliders before the clone can tick.
                foreach (var component in Root.GetComponentsInChildren<MonoBehaviour>(true))
                    component.enabled = false;
                foreach (var c in Root.GetComponentsInChildren<Collider>(true))
                {
                    c.excludeLayers = (LayerMask)(-1);
                    c.includeLayers = (LayerMask)0;
                    c.layerOverridePriority = int.MaxValue;
                }

                foreach (var rb in Root.GetComponentsInChildren<Rigidbody>(true))
                    rb.isKinematic = true;
                Actor.m_AutoSetDefeatedFlag = false;
                Actor.m_DefeatedNoDrop = true;
                Actor.m_IsContinueSaveTarget = false;
                Actor.IsTempSaveTarget = false;
                Actor.m_IsEnemyIDOwner = false;
                for (var node = Actor.transform; node != null && node != parent.transform; node = node.parent) node.gameObject.SetActive(true);
                Root.transform.position += point - Actor.transform.position;
                Root.SetActive(true);
                parent.SetActive(true);
                int max = source.HP != null && source.HP.Max > 0 ? source.HP.Max : source.m_MaxHP;
                if (max <= 0)
                    throw new InvalidOperationException("该模板没有可用的战斗生命值");
                // These encounter controllers initialize from waypoints or pools owned by the original level.
                SceneBound = Actor.m_EnemyID == Il2Cpp.EnemyID.EnmID_Gravekeeper || Actor.m_EnemyID == Il2Cpp.EnemyID.EnmID_LeechBoss || Actor.m_EnemyID == Il2Cpp.EnemyID.EnmID_Priest_Scythe;
                if (!SceneBound) Actor.SingleSetup();
                Actor.Lelia = ManagerList.Object.Lelia;
                if (Actor.TimeSetting == null)
                    Actor.TimeSetting = ManagerList.Time.GetTimeRate(Actor.TimeType);
                if (SceneBound) Actor.HP = new HP();
                else { Actor.Teleport(point, true, false); Actor.SetUpHP(); }
                if (Actor.HP == null)
                    throw new InvalidOperationException("初始化敌人生命值失败");
                Actor.HP.SetUp(max, max);
                if (!SceneBound) Actor.StartRunning();
                senders = Root.GetComponentsInChildren<DamageSenderCollider>(true).ToArray();
                receivers = Root.GetComponentsInChildren<DamageReceiverCollider>(true).ToArray();

                foreach (var c in receivers)
                {
                    c.OwnerObject = Actor.Cast<IDamageReceiverOwner>();
                    if (c.Collider == null)
                        c.Collider = c.GetComponent<Collider>();
                }

                foreach (var c in senders)
                {
                    c.OwnerObject = Actor.Cast<IDamageSenderOwner>();
                    if (c.Collider == null)
                        c.Collider = c.GetComponent<Collider>();
                }

                if (Actor.m_DamageReceiverManger != null)
                    Actor.m_DamageReceiverManger.SetUpID();
                animator = Root.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
                attack = idle = walk = "";
                if (animator != null)
                {
                    animator.enabled = true;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.applyRootMotion = false;
                    var clips = animator.runtimeAnimatorController.animationClips;
                    foreach (var c in clips)
                    {
                        if (c == null || !animator.HasState(0, Animator.StringToHash(c.name)))
                            continue;
                        string n = c.name.ToLowerInvariant();
                        if (attack.Length == 0 && (n == "attack" || n == "attack1" || n.EndsWith("_attack")) && !n.Contains("hold"))
                        {
                            attack = c.name;
                        }

                        if (idle.Length == 0 && (n == "idle" || n == "wait" || n.EndsWith("_idle")))
                            idle = c.name;
                        if (walk.Length == 0 && (n == "walk" || n.EndsWith("_walk")))
                            walk = c.name;
                    }
                }

                foreach (var line in Root.GetComponentsInChildren<LineRendererToAnimation>(true))
                    line.enabled = true;
                if (Actor.m_EnemyID == Il2Cpp.EnemyID.EnmID_LeechBabySplash)
                {
                    var sprite = Actor.GetComponentInChildren<SpriteRenderer>(true);
                    if (sprite != null) sprite.enabled = true;
                }
                AsVictim = new ArenaVictim(this, receivers);
                move = new ArenaNativeMove(Actor);
                Play(idle);
            }
            catch
            {
                Root.SetActive(false);
                UObj.Destroy(Root);
                throw;
            }
        }

        void Play(string clip, bool restart = false)
        {
            if (animator == null || clip.Length == 0 || (!restart && clip == animation))
                return;
            animator.Play(Animator.StringToHash(clip), 0, 0f);
            animation = clip;
        }

        internal void Stop()
        {
            if (move != null)
                move.Stop();
            ReleaseReservation();
            Target = 0;
            nextAction = nativeEnd = 0;
            landed = false;
            if (Life > 0)
                Play(idle);
        }

        internal void Order(ArenaVictim target, bool native)
        {
            Stop();
            if (native)
                move.Start();
            Native = native;
            Target = target.Id;
            Last = "追击 " + target.Label;
        }

        void Face(float dx)
        {
            if (Math.Abs(dx) < .015f)
                return;
            if (Actor.Direction != null)
            {
                Actor.Direction.SetLeft(dx < 0, true);
                Actor.Direction.Update();
            }

            var pivot = Actor.m_TransformDirection;
            if (pivot == null)
                pivot = Actor.m_Root;
            var hit = move.Sender == null ? null : move.Sender.Collider;
            if (pivot == null)
                return;
            if (hit != null && !hit.transform.IsChildOf(pivot) && Actor.m_Root != null && hit.transform.IsChildOf(Actor.m_Root))
                pivot = Actor.m_Root;
            var scale = pivot.localScale;
            if (hit != null && hit.enabled && hit.gameObject.activeInHierarchy)
            {
                float offset = hit.bounds.center.x - Position.x;
                if (Math.Abs(offset) > .045f)
                {
                    if (offset * dx < 0)
                    {
                        scale.x = -scale.x;
                        pivot.localScale = scale;
                    }

                    return;
                }
            }

            scale.x = Math.Abs(scale.x) * (((dx < 0) == Actor.m_IsDefaultIsLeft) ? 1f : -1f);
            pivot.localScale = scale;
        }

        internal void Tick(ArenaFighter foe, float now, float dt) => Tick(foe.AsVictim, now, dt);

        internal void Tick(ArenaVictim victim, float now, float dt)
        {
            if (needsReadback && expectedOpponent == victim.Id)
            {
                if (victim.Life < beforeHit)
                {
                    Hits++;
                    Last = (Native ? "原生" : "自定义") + "命中 " + victim.Label + "  −" + (beforeHit - victim.Life);
                    ReleaseReservation();
                }
                else if (now >= expiry)
                {
                    Last = "游戏未确认伤害";
                    ReleaseReservation();
                }
                else
                    return;
            }

            if (Life <= 0 || victim.Life <= 0)
            {
                Stop();
                return;
            }

            var a = Position;
            var b = victim.Position;
            float dx = b.x - a.x;
            Face(dx);
            float reach = Native ? move.Reach : .68f;
            if (now >= nativeEnd && (Math.Abs(dx) > reach + .06f || Math.Abs(b.y-a.y) > .5f || Math.Abs(b.z-a.z) > .35f || (Native && Math.Abs(dx) < reach - .10f)))
            {
                var target = new Vector3(b.x - (Math.Abs(dx) < .001f ? (Id < victim.Id ? 1 : -1) : Math.Sign(dx)) * reach, b.y, b.z);
                var next = Vector3.MoveTowards(a, target, 2.8f * dt);
                if (SceneBound || Actor.gameObject != Root) Root.transform.position += next - a;
                else Actor.Teleport(next, true, false);
                Play(walk);
                return;
            }

            if (!Native)
            {
                if (now < nextAction)
                    return;
                nextAction = now + .9f;
                Play(attack, true);
                var damage = DamageParameter.SimpleDamage(Math.Max(1, Math.Min(24, Max / 12)));
                Submit(victim, null, damage, now);
                return;
            }

            if (now >= nextAction && !move.InMotion)
            {
                move.Strike();
                nativeEnd = now + 1.25f;
                nextAction = now + 1.4f;
                landed = false;
                Last = "出招：" + move.Name + " → " + victim.Label;
            }

            if (landed || !move.HitWindow)
                return;
            var sender = move.Sender;
            var sc = sender.Collider;
            foreach (var receiver in victim.Receivers)
            {
                var rc = receiver.Collider;
                if (rc == null || !rc.enabled || !rc.gameObject.activeInHierarchy)
                    continue;
                Vector3 direction;
                float distance;
                if (!Physics.ComputePenetration(sc, sc.transform.position, sc.transform.rotation, rc, rc.transform.position, rc.transform.rotation, out direction, out distance))
                    continue;
                landed = true;
                Last = "判定相交：" + move.State;
                Submit(victim, receiver.OwnerObject, sender.m_DamageParameter, now);
                return;
            }
        }

        void Submit(ArenaVictim victim, IDamageReceiverOwner receiver, DamageParameter damage, float now)
        {
            if (victim.ReservedBy != 0 && victim.ReservedBy != Id)
                return;
            victim.ReservedBy = Id;
            reservedVictim = victim;
            beforeHit = victim.Life;
            expectedOpponent = victim.Id;
            needsReadback = true;
            expiry = now + .45f;
            // Native sender-to-enemy routing normally filters allies. Submit its authored parameter only
            // after the actual move window and a penetrating hitbox; the game applies damage to this receiver.
            victim.Damage(Actor, receiver, damage);
        }

        void ReleaseReservation()
        {
            if (reservedVictim != null && reservedVictim.ReservedBy == Id)
                reservedVictim.ReservedBy = 0;
            needsReadback = false;
            reservedVictim = null;
        }

        internal void Remove()
        {
            if (Root != null)
            {
                Stop();
                Root.SetActive(false);
                UObj.Destroy(Root);
            }
        }
    }
    internal sealed class ArenaVictim
    {
        readonly ArenaFighter fighter;
        internal readonly Lelia Player;
        internal readonly DamageReceiverCollider[] Receivers;
        internal int ReservedBy;
        internal int Id => fighter == null ? Sanctum.Status.ArenaRules.PlayerId : fighter.Id;
        internal string Label => fighter == null ? "主角" : "#" + fighter.Id;
        internal int Life => fighter == null ? Player.HP.Current : fighter.Life;
        internal Vector3 Position => fighter == null ? Player.Position : fighter.Position;
        internal ArenaVictim(ArenaFighter unit, DamageReceiverCollider[] receivers) { fighter = unit; Receivers = receivers; }
        internal ArenaVictim(Lelia player) { Player = player; Receivers = player.GetComponentsInChildren<DamageReceiverCollider>(true).ToArray(); }
        internal void Damage(EnemyObject actor, IDamageReceiverOwner receiver, DamageParameter damage)
        {
            if (fighter == null) ManagerList.Damage.AddDamageToLelia(actor.Cast<IDamageSenderOwner>(), damage);
            else if (fighter.SceneBound) fighter.Actor.HP.Sub(damage.Power, false);
            else ManagerList.Damage.AddDamageToNotPlayerReceiverSimple(receiver ?? fighter.Actor.Cast<IDamageReceiverOwner>(), damage);
        }
    }
}

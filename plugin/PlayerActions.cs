using System;
using Il2Cpp;
using Il2CppSiNiSistar2;
using Il2CppSiNiSistar2.Damage;
using Il2CppSiNiSistar2.Manager;
using Il2CppSiNiSistar2.Obj;
using Il2CppSiNiSistar2.Obj.Animation;
using Il2CppUniRx;
using Sanctum.Status;
using UnityEngine;
using NumericsVector = System.Numerics.Vector3;

namespace Sanctum.Game
{
    internal sealed class PlayerActions
    {
        internal Assist Modes { get; private set; }
        internal string Issue { get; private set; } = "";
        Lelia player;
        EnemyObject target;
        Collider hurtbox;
        readonly MagicArrowLead lead = new MagicArrowLead();
        float nextScan;
        Il2CppSystem.Object flightOwner;
        Gravity gravity;
        Il2CppSystem.IDisposable shotSubscription, hitEndSubscription, damageSubscription;
        AttackActionBase recovery;
        AnimState recoveryState;
        AnimationClip measuredClip;
        int measuredState;
        float inputWindow = -1;
        int nextSwingFrame;
        bool queuedMelee;

        bool Has(Assist mode) { return (Modes & mode) != 0; }

        internal void Set(Assist modes)
        {
            if ((modes & ~Assist.All) != 0) throw new ArgumentOutOfRangeException(nameof(modes));
            Issue = "";
            if (modes == Modes) return;
            Detach();
            Modes = modes;
        }

        internal void Detach()
        {
            if (shotSubscription != null) { shotSubscription.Dispose(); shotSubscription = null; }
            if (hitEndSubscription != null) { hitEndSubscription.Dispose(); hitEndSubscription = null; }
            if (damageSubscription != null) { damageSubscription.Dispose(); damageSubscription = null; }
            if (gravity != null)
            {
                gravity.GravityRate.ReleaseValue(flightOwner);
                gravity = null;
                if (player != null && player.ActorHandler != null)
                {
                    var velocity = player.ActorHandler.Velocity;
                    player.ActorHandler.JumpHorizontalSpeed = 0;
                    velocity.y = 0;
                    player.ActorHandler.SetVelocity(velocity);
                }
            }
            if (player != null && queuedMelee && player.Melee?.AutoMelee != null)
                player.Melee.AutoMelee.m_State = AutoMelee.State.Idle;
            queuedMelee = false;
            lead.Clear();
            player = null; target = null; hurtbox = null; recovery = null;
            nextScan = 0; nextSwingFrame = 0; measuredClip = null;
        }

        static bool CanAct(Lelia p)
        {
            if (ManagerList.IsForbiddenManagerAccessState || !ManagerList.HasDoneSceneSetUp ||
                ManagerList.Object == null || ManagerList.Sequence == null || ManagerList.Sequence.IsActiveChangeScene ||
                p == null || !p.IsSetupEnd || p.IsHP0 || p.IsHold || p.Input == null ||
                p.ActorHandler == null || !p.ActorHandler.IsEnabled || p.LeliaAnimation == null ||
                p.LeliaAnimation.IsStopLaspUpdate || p.TimeSetting == null || p.TimeSetting.Scale <= 0 ||
                Time.timeScale <= 0 || ManagerList.Object.IsCinematicEvent) return false;
            var ui = ManagerList.UIList;
            return (ui == null || ((ui.CharacterMenu == null || !ui.CharacterMenu.IsOpen) &&
                (ui.PauseMenu == null || !ui.PauseMenu.IsOpen))) &&
                (ManagerList.Event == null || !ManagerList.Event.IsEventPlaying);
        }

        static Il2CppSystem.IDisposable Listen<T>(Subject<T> subject, Action<T> action)
        {
            return ObservableExtensions.Subscribe<T>(subject.Cast<Il2CppSystem.IObservable<T>>(),
                (Il2CppSystem.Action<T>)action);
        }

        void Bind(Lelia p)
        {
            player = p;
            if (Has(Assist.Flight))
            {
                if (flightOwner == null) flightOwner = new Il2CppSystem.Object();
                gravity = p.Gravity;
                gravity.GravityRate.ResitValue(flightOwner, 0f);
            }
            if (Has(Assist.Aim | Assist.Lead | Assist.Repeat) && p.MagicArrow != null)
                shotSubscription = Listen<Arrow>(p.MagicArrow.OnShotArrowSubject, Shot);
            if (Has(Assist.Repeat) && p.m_LeliaAnimationEvent != null)
                hitEndSubscription = Listen<Unit>(p.m_LeliaAnimationEvent.ActionCollisionOFFProp, _ => HitEnded());
            if (Has(Assist.Repeat) && ManagerList.Damage != null)
                damageSubscription = Listen<NotifyHitArgument>(ManagerList.Damage.OnDamageHappenAfter, MeleeHit);
        }

        internal void Tick()
        {
            if (Modes == Assist.None) return;
            try { UpdateActions(); }
            catch (Exception ex) { StopOnError(ex); }
        }

        void StopOnError(Exception cause)
        {
            Modes = Assist.None;
            Issue = "行动辅助已关闭：" + cause.GetBaseException().Message;
            try { Detach(); }
            catch (Exception ex) { Issue += "。恢复角色状态时：" + ex.GetBaseException().Message; }
            MelonLoader.MelonLogger.Warning(Issue);
        }

        void UpdateActions()
        {
            var p = PlayerTravel.Player();
            if (!CanAct(p) || ManagerList.Sequence.ActvieSceneID == SceneID.Character_Setting ||
                ManagerList.Sequence.ActvieSceneID.ToString().StartsWith("Gallery", StringComparison.Ordinal))
            {
                if (player != null || shotSubscription != null || gravity != null) Detach();
                return;
            }
            if (player != p) { Detach(); Bind(p); }
            if (Has(Assist.Aim | Assist.Lead | Assist.Attack) && Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .10f;
                SelectTarget();
            }
            if (Has(Assist.Aim | Assist.Lead))
            {
                if (TargetReady())
                {
                    if (Has(Assist.Lead))
                        ObserveTarget();
                    player.Direction.TurnToPosition(hurtbox.bounds.center, true, false);
                }
                else lead.Clear();
            }
            if (Has(Assist.Repeat))
            {
                if (recovery == null) CheckInputWindow();
                if (recovery != null) EndRecovery();
            }
            if (Has(Assist.Repeat | Assist.Attack)) Attack();
        }

        internal void FixedTick()
        {
            if (!Has(Assist.Flight) || player == null || gravity == null) return;
            try { if (CanAct(player)) Fly(); }
            catch (Exception ex) { StopOnError(ex); }
        }

        void Fly()
        {
            var input = player.Input;
            float x = input.MoveValue * (input.IsPressedRun ? player.GetRunSpeed() : player.GetWalkSpeed());
            float y = Mathf.Clamp(input.UpDownValue, -1, 1) * Mathf.Max(2.5f, player.GetRunSpeed() * 2);
            var actor = player.ActorHandler;
            if (actor.IsGrounded && y > 0) actor.JumpInit(y, 0);
            // The native motor adds jump drift to its walk velocity in the air.
            var velocity = actor.Velocity;
            actor.JumpHorizontalSpeed = actor.IsGrounded ? 0 : x - velocity.x;
            velocity.y = y;
            actor.SetVelocity(velocity);
        }

        bool TargetReady()
        {
            return target != null && target.gameObject.activeInHierarchy && target.IsLiving &&
                target.HP != null && target.HP.Current > 0 && hurtbox != null &&
                hurtbox.enabled && hurtbox.gameObject.activeInHierarchy;
        }

        void SelectTarget()
        {
            target = null; hurtbox = null;
            var objects = ManagerList.Object.GetSiNiObjectList();
            var camera = ManagerList.Camera == null ? null : ManagerList.Camera.MainCamera;
            if (objects == null || camera == null) return;
            var origin = player.ActorHandler.Center;
            float closest = 9f * 9f;
            for (int i = 0; i < objects.Count; i++)
            {
                var enemy = objects[i]?.TryCast<EnemyObject>();
                if (enemy == null || !enemy.gameObject.activeInHierarchy || !enemy.IsLiving ||
                    enemy.HP == null || enemy.HP.Current <= 0 || enemy.m_DamageReceiverManger == null) continue;
                var groups = enemy.m_DamageReceiverManger.m_DamageReceiverGroups;
                if (groups == null) continue;
                foreach (var group in groups)
                {
                    if (group == null || group.m_ReceiverColliders == null) continue;
                    foreach (var receiver in group.m_ReceiverColliders)
                    {
                        if (receiver == null || receiver.IsIgnoreReceiverCollider) continue;
                        var box = receiver.Collider;
                        if (box == null || !box.enabled || !box.gameObject.activeInHierarchy) continue;
                        var point = box.bounds.center;
                        float distance = (point - origin).sqrMagnitude;
                        if (distance >= closest) continue;
                        var uv = camera.WorldToViewportPoint(point);
                        if (uv.z <= 0 || uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) continue;
                        if (Physics.Linecast(origin, point, LayerConst.WallLayerMask | LayerConst.GroundLayerMask,
                            QueryTriggerInteraction.Ignore)) continue;
                        closest = distance; target = enemy; hurtbox = box;
                    }
                }
            }
        }

        void Shot(Arrow arrow)
        {
            try { ResolveShot(arrow); }
            catch (Exception ex) { StopOnError(ex); }
        }

        void ObserveTarget()
        {
            var root = target.Position;
            lead.Observe(target.Pointer, new NumericsVector(root.x, root.y, root.z), Time.fixedTime);
        }

        void ResolveShot(Arrow arrow)
        {
            if (!CanAct(player) || arrow == null) return;
            if (Has(Assist.Aim | Assist.Lead) && TargetReady())
            {
                var delta = hurtbox.bounds.center - arrow.transform.position;
                float speed = arrow.InnerSpeed.magnitude;
                if (speed > .01f && delta.sqrMagnitude > .0001f)
                {
                    Vector3 direction;
                    if (Has(Assist.Lead)) ObserveTarget();
                    float scale = arrow.TimeSetting == null ? 1f : arrow.TimeSetting.Scale;
                    NumericsVector predicted;
                    if (Has(Assist.Lead) && lead.TryDirection(new NumericsVector(delta.x, delta.y, delta.z), speed,
                        arrow.Gravity, scale, Time.fixedDeltaTime, out predicted))
                        direction = new Vector3(predicted.X, predicted.Y, predicted.Z);
                    else
                    {
                        float t = delta.magnitude / speed;
                        delta.y += .5f * Mathf.Abs(arrow.Gravity) * t * t;
                        direction = delta.normalized;
                    }
                    arrow.InnerSpeed = direction * speed;
                    arrow.SetDirectionToSenderCollider(direction);
                }
            }
            if (Has(Assist.Repeat)) MarkRecovery(player.MagicArrow);
        }

        void HitEnded()
        {
            if (!Has(Assist.Repeat) || !CanAct(player)) return;
            switch (player.LeliaAnimation.CurrentAnimProc)
            {
                case AnimProc.Melee: MarkRecovery(player.Melee); break;
                case AnimProc.MagicSword: MarkRecovery(player.MagicSword); break;
            }
        }

        void MeleeHit(NotifyHitArgument hit)
        {
            if (!Has(Assist.Repeat) || player == null || !player.Melee.IsAction ||
                hit == null || !hit.IsDamagedHp || hit.DamageStack == null) return;
            var sender = hit.DamageStack.m_SenderCollider;
            if (sender != null && sender == player.Melee.CurrentSenderCollider)
                MarkRecovery(player.Melee);
        }

        void MarkRecovery(AttackActionBase action)
        {
            recovery = action;
            recoveryState = player.LeliaAnimation.CurrentAnimState;
        }

        void CheckInputWindow()
        {
            var proc = player.LeliaAnimation.CurrentAnimProc;
            if (proc != AnimProc.Melee && proc != AnimProc.MagicSword) return;
            var animator = player.m_Animator;
            var info = animator.GetCurrentAnimatorStateInfo(0);
            if (measuredClip == null || measuredState != info.fullPathHash)
            {
                measuredState = info.fullPathHash;
                var clips = animator.GetCurrentAnimatorClipInfo(0);
                measuredClip = clips.Length == 0 ? null : clips[0].clip;
                inputWindow = -1;
                if (measuredClip == null) return;
                foreach (var ev in measuredClip.events)
                    if (ev.functionName == "BI_AcceptInput" || ev.functionName == "OnAttackCollisionOFF")
                        inputWindow = Mathf.Max(inputWindow, ev.time);
            }
            if (inputWindow >= 0 && info.normalizedTime < 1f && info.normalizedTime * measuredClip.length >= inputWindow)
                MarkRecovery(proc == AnimProc.Melee ? (AttackActionBase)player.Melee : player.MagicSword);
        }

        void EndRecovery()
        {
            var action = recovery;
            recovery = null;
            if (!action.IsAction || player.LeliaAnimation.CurrentAnimState != recoveryState) return;
            var anim = player.m_Animator;
            var info = anim.GetCurrentAnimatorStateInfo(0);
            var clips = anim.GetCurrentAnimatorClipInfo(0);
            if (clips.Length == 0) return;
            foreach (var clip in clips)
            {
                if (clip.clip == null) continue;
                float now = info.normalizedTime * clip.clip.length;
                foreach (var ev in clip.clip.events)
                    if (ev.time > now + .001f && (ev.functionName == "OnAttackCollisionON" || ev.functionName == "OnArrowEvent")) return;
            }
            anim.Play(info.fullPathHash, 0, 1f);
            action.OnEndAnimation();
            nextSwingFrame = Time.frameCount + 1;
        }

        void Attack()
        {
            var melee = player.Melee;
            var arrow = player.MagicArrow;
            if (melee == null || Time.frameCount < nextSwingFrame) return;
            if (melee.IsAction) queuedMelee = false;
            var proc = player.LeliaAnimation.CurrentAnimProc;
            if ((proc != AnimProc.Normal && proc != AnimProc.Jump) || melee.IsAction ||
                (arrow != null && arrow.IsAction) || (player.MagicSword != null && player.MagicSword.IsAction)) return;
            bool swing = Has(Assist.Repeat) && player.Input.Attack != null && player.Input.Attack.IsPressed();
            bool shoot = false;
            if (!swing && Has(Assist.Attack) && TargetReady())
            {
                var center = player.ActorHandler.Center;
                var delta = hurtbox.ClosestPoint(center) - center;
                swing = Mathf.Abs(delta.x) <= .75f && Mathf.Abs(delta.y) <= .7f;
                shoot = !swing && arrow != null && arrow.ArrowData != null && arrow.ArrowData.Level > 0 &&
                    ManagerList.PlayerStatus != null && !ManagerList.PlayerStatus.DisableMagic &&
                    !ManagerList.PlayerStatus.UnUsedMagic &&
                    player.MP != null && player.MP.Current >= Mathf.Max(1, arrow.m_UseMP);
                if (swing || shoot) player.Direction.TurnToPosition(hurtbox.bounds.center, true, false);
            }
            if (swing && melee.AutoMelee != null && melee.AutoMelee.m_State == AutoMelee.State.Idle)
            {
                melee.AutoMelee.Attack(); queuedMelee = true;
            }
            else if (shoot && (!Has(Assist.Lead) || lead.CanRelease(Time.fixedTime)) && arrow.State == MagicArrow.EState.Idle)
            {
                arrow.PressedThisFrame();
                arrow.Pressed();
                arrow.UpdateAction();
            }
        }
    }
}

using System;
using Il2Cpp;
using Il2CppSiNiSistar2.Damage;
using Il2CppSiNiSistar2.Obj;
using UnityEngine;
using TokenSource = Il2CppSystem.Threading.CancellationTokenSource;

namespace Sanctum.Game
{
    // Use an explicitly identified native move and its authored sender. A body collider alone is not a move.
    internal sealed class ArenaNativeMove
    {
        readonly EnemyObject actor;
        readonly Enenuth jumper;
        readonly DemiHumanM warrior;
        TokenSource lifetime;
        internal readonly DamageSenderCollider Sender;
        internal readonly string Name;
        internal string Fault = "";
        internal bool Ready
        {
            get
            {
                return Fault.Length == 0 && Sender != null && Sender.Collider != null && Sender.m_DamageParameter != null && Sender.m_DamageParameter.Power > 0;
            }
        }

        internal ArenaNativeMove(EnemyObject actor)
        {
            this.actor = actor;
            jumper = actor.m_EnemyID == EnemyID.EnmID_Enenuth ? actor.TryCast<Enenuth>() : null;
            warrior = actor.m_EnemyID == EnemyID.EnmID_DemiHumanM_Club || actor.m_EnemyID == EnemyID.EnmID_DemiHumanM_Axe ? actor.TryCast<DemiHumanM>() : null;
            if (jumper != null)
            {
                Sender = jumper.m_JumpAttackCollider_AllAge;
                Name = "跳击";
            }
            else if (warrior != null)
            {
                Sender = warrior.m_DamageSenderColliderAttack;
                Name = "近战挥击";
            }
            else
                Name = "此怪物尚无适配招式";
        }

        internal string State
        {
            get
            {
                if (lifetime == null)
                    return "";
                return jumper != null ? jumper.SequenceDict.NowState.ToString() : warrior.SequenceDict.NowState.ToString();
            }
        }

        internal float Reach
        {
            get
            {
                return warrior != null ? .32f : .15f;
            }
        }

        internal bool InMotion
        {
            get
            {
                return lifetime != null && (jumper != null ? jumper.SequenceDict.NowState == Enenuth.State.JumpStart || jumper.SequenceDict.NowState == Enenuth.State.Jump : warrior.SequenceDict.NowState == DemiHumanM.State.Attack);
            }
        }

        internal bool HitWindow
        {
            get
            {
                if (lifetime == null || !Ready || !Sender.gameObject.activeInHierarchy || !Sender.Collider.enabled)
                    return false;
                return jumper != null ? jumper.SequenceDict.NowState == Enenuth.State.Jump : warrior.SequenceDict.NowState == DemiHumanM.State.Attack;
            }
        }

        internal void Start()
        {
            if (!Ready)
                throw new InvalidOperationException(Fault.Length > 0 ? Fault : Name + "不可用");
            if (lifetime != null)
                return;
            lifetime = new TokenSource();
            try
            {
                var task = actor.StartTask(lifetime.Token).GetAwaiter();
                if (task.IsCompleted)
                    task.GetResult();
                if (jumper != null)
                {
                    foreach (Enenuth.State state in Enum.GetValues(typeof(Enenuth.State)))
                        if (state != Enenuth.State.Wait && state != Enenuth.State.Walk && state != Enenuth.State.JumpStart && state != Enenuth.State.Jump && state != Enenuth.State.Damage && state != Enenuth.State.Dead)
                            jumper.SequenceDict.TestDisableStateHash.Add(state);
                }
                else
                {
                    foreach (DemiHumanM.State state in Enum.GetValues(typeof(DemiHumanM.State)))
                        if (state != DemiHumanM.State.Ready && state != DemiHumanM.State.Idle && state != DemiHumanM.State.Walk && state != DemiHumanM.State.Attack && state != DemiHumanM.State.Damage && state != DemiHumanM.State.Dead)
                            warrior.SequenceDict.TestDisableStateHash.Add(state);
                }
            }
            catch (Exception ex)
            {
                Fault = "原生招式启动失败：" + ex.GetBaseException().Message;
                Stop();
                throw;
            }
        }

        internal void Strike()
        {
            if (jumper != null)
                jumper.SequenceDict.ChangeStateForce(Enenuth.State.JumpStart, null);
            else
                warrior.SequenceDict.ChangeStateForce(DemiHumanM.State.Attack, null);
        }

        internal void Stop()
        {
            if (lifetime == null)
                return;
            var token = lifetime;
            lifetime = null;
            try
            {
                token.Cancel();
                if (jumper != null)
                    jumper.SequenceDict.Cancel();
                else
                    warrior.SequenceDict.Cancel();
            }
            finally
            {
                token.Dispose();
            }
        }
    }
}

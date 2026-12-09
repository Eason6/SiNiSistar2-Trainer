using System;
using System.IO;
using System.Linq;
using Il2Cpp;
using Il2CppSiNiSistar2;
using Il2CppSiNiSistar2.Obj;
using Il2CppCysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObj = UnityEngine.Object;
using Token = Il2CppSystem.Threading.CancellationToken;

namespace Sanctum.Game
{
    internal sealed partial class Arena
    {
        Template loading;
        Scene donor;
        SceneID donorId;
        UniTask<Scene> loadTask;
        UniTask unloadTask;
        bool unloading;
        bool donorNotified;
        string loadSession;

        void EnsureIndex()
        {
            if (Templates.Count != 0) return;
            using (var reader = new StreamReader(typeof(Arena).Assembly.GetManifestResourceStream("arena-species.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var f = line.Split('\t');
                    if (f.Length != 6) throw new InvalidDataException("物种目录格式错误");
                    Templates.Add(new Template {
                        Id = nextId++, Key = f[0], Enemy = (EnemyID)Enum.Parse(typeof(EnemyID), f[1]),
                        Scene = f[2], ObjectName = f[3], ActorType = f[4], Name = f[5] + " (" + f[0] + ")"
                    });
                }
            }
        }

        static Transform CommonParent(Transform a, Transform b)
        {
            if (b == null) return a;
            while (a != null && a != b && !b.IsChildOf(a)) a = a.parent;
            return a;
        }

        // Keep the supporting model for a nested part. Some bosses store their parts as
        // sibling objects and refer to them through scene fields instead of parenting them.
        static Transform ModelRoot(EnemyObject actor)
        {
            var anchor = actor.transform;
            if (anchor.parent != null)
            {
                var parent = anchor.parent.GetComponentInParent<EnemyObject>(true);
                if (parent != null) anchor = parent.transform;
            }
            var cluster = actor.TryCast<Il2CppEnemy.Character.Sewage.MeatTentacleCluster.ClusterBase>();
            if (cluster != null)
            {
                if (cluster.m_Cluster1 != null) anchor = CommonParent(anchor, cluster.m_Cluster1.transform);
                if (cluster.m_Cluster2 != null) anchor = CommonParent(anchor, cluster.m_Cluster2.transform);
                if (cluster.m_Cluster3 != null) anchor = CommonParent(anchor, cluster.m_Cluster3.transform);
            }
            var region = actor.TryCast<Region>();
            if (region != null && region.m_RegionParts != null)
                foreach (var part in region.m_RegionParts)
                    if (part != null) anchor = CommonParent(anchor, part.transform);

            if (anchor == null || anchor.parent == null || anchor.GetComponentInChildren<Camera>(true) != null ||
                anchor.GetComponentInChildren<Lelia>(true) != null) anchor = actor.transform;
            if (anchor.GetComponentInChildren<Renderer>(true) == null && anchor.parent != null && anchor.parent.parent != null &&
                anchor.parent.GetComponentsInChildren<EnemyObject>(true).Length == 1)
                anchor = anchor.parent;
            return anchor;
        }

        void CaptureScene(Scene scene, bool local)
        {
            var actors = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EnemyObject>(true).ToArray())
                .Where(e => e != null && !IsOurs(e.transform)).ToLookup(e => e.m_EnemyID);
            foreach (var t in Templates)
            {
                if (!local && t.Scene != scene.name) continue;
                var candidates = actors[t.Enemy];
                var actor = candidates.FirstOrDefault(e => e.name == t.ObjectName && e.GetIl2CppType().Name == t.ActorType);
                if (actor == null && local && t.Enemy != EnemyID.None)
                    actor = candidates.FirstOrDefault(e => e.GetIl2CppType().Name == t.ActorType);
                if (actor == null) continue;
                if (local) t.Local = true;
                if (t.Source != null) continue;
                var anchor = ModelRoot(actor);
                var members = anchor.GetComponentsInChildren<EnemyObject>(true).ToArray();
                int index = Array.FindIndex(members, e => e == actor);
                if (index < 0) continue;
                var copy = UObj.Instantiate(anchor.gameObject, library.transform, false);
                copy.name = "SanctumArena-Template-" + t.Id;
                t.ComponentIndex = index;
                t.Root = copy;
                t.Source = copy.GetComponentsInChildren<EnemyObject>(true)[index];
                if (local && actor.HP != null && actor.HP.Max > 0) t.Source.m_MaxHP = actor.HP.Max;
            }
        }

        void BeginLoad(Template t)
        {
            donorId = (SceneID)Enum.Parse(typeof(SceneID), t.Scene);
            if (!SceneLoader.Instance.ContainsScene(donorId))
            {
                Cancel();
                throw new InvalidOperationException("当前游戏版本缺少来源场景 " + t.Scene);
            }
            if (SceneManager.GetSceneByName(t.Scene).isLoaded)
            {
                Cancel();
                throw new InvalidOperationException("来源场景正在切换或缺少该物种，请稍后重试");
            }
            loading = t;
            donorNotified = false;
            loadSession = Session;
            donor = default(Scene);
            try
            {
                loadTask = SceneLoader.Instance.LoadSceneAsync(donorId);
                Message = "正在读取 " + t.Name;
            }
            catch { loading = null; Cancel(); throw; }
        }

        internal bool SourceLoaded(string name)
        {
            if (loading == null || name != loading.Scene || unloading || donorNotified) return false;
            donor = SceneManager.GetSceneByName(name);
            if (!donor.IsValid()) return false;
            donorNotified = true;
            foreach (var root in donor.GetRootGameObjects()) root.SetActive(false);
            return true;
        }

        internal bool SourceUnloaded(string name) => loading != null && name == loading.Scene && unloading;

        void TickLibrary()
        {
            if (loading == null) return;
            try
            {
                if (unloading)
                {
                    if ((int)unloadTask.Status == 0) return;
                    unloadTask.GetAwaiter().GetResult();
                    unloading = false;
                    loading = null;
                    return;
                }
                if ((int)loadTask.Status == 0) return;
                donor = loadTask.GetAwaiter().GetResult();
                try
                {
                    if (loadSession == Session && library != null)
                    {
                        foreach (var root in donor.GetRootGameObjects()) root.SetActive(false);
                        CaptureScene(donor, false);
                        if (loading.Source == null) throw new InvalidOperationException("在来源场景找不到 " + loading.Name);
                        if (armed == loading && pendingPoints != null) PlaceBatch(pendingPoints);
                        else if (armed == loading) Message = "左键放置 " + batchSize + " 只，右键取消";
                    }
                }
                finally
                {
                    unloading = true;
                    unloadTask = null;
                    unloadTask = SceneLoader.Instance.UnloadSceneAsync(donorId, donor, new Token());
                }
            }
            catch (Exception ex)
            {
                if (armed == loading) Cancel();
                Message = "读取物种失败：" + ex.GetBaseException().Message;
                if (!unloading || unloadTask == null || (int)unloadTask.Status != 0) { unloading = false; loading = null; }
            }
        }
    }
}

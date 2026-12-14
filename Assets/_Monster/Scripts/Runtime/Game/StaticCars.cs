// 12-11 用户：所有的车都要能抓（MR 和 VR 都是），不只是敌方的车。
// 以前能抓的只有车道上开着的车（Traffic）和追兵；停车场里的车（ParkedCar）、楼边院子里的车（YardCar）、被压扁留在路上的车都抓不了。
// 这里把它们当成一个“道具来源”（GameView.IPropSource）：手靠近时一样有青白描边预选（GameView.DrawGrabHints），合手就从原处摘下来，
// 之后跟手 / 扔 / 落地变残骸都走路上那批车的同一套。
//   · 停着的车城市生成后被合进了静态大网格（CityBatch），摘之前先把它从合批里剔出来（CityBuilder.DetachPart）；
//   · 停着的车用的是简化模型（远看够用），抓到眼前换回完整模型（CityBuilder.FullCarMesh）；
//   · 楼倒下 / 瓦砾 / 重型军车碾过时，停着的车也会被压扁（GameView.FlattenCars 调 TakeForFlatten），压扁的车照样能抓。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class StaticCars : GameView.IPropSource
    {
        class Car { public Transform t; public MeshRenderer r; public MeshFilter mf; public float len; public bool flat; }
        readonly List<Car> cars = new();
        readonly CityBuilder builder;
        /// <summary>被摘走时通知（GameView 把它从压扁车列表里去掉，免得超量清理时把手里的车删了）</summary>
        public System.Action<Transform> onTake;

        public StaticCars(CityBuilder b)
        {
            builder = b;
            if (b == null || !b.root) return;
            foreach (var r in b.root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name == "ParkedCar" || r.name == "YardCar") Add(r.transform, false);
        }
        public int Count => cars.Count;
        /// <summary>12-14 不再当停着的车（失控打横的车回过神开走了）：只从名单里拿掉，不换模型、不通知</summary>
        public void Forget(Transform t) => cars.RemoveAll(c => c.t == t);
        /// <summary>自检（TrafficAudit）：每辆停着的车的变换和长度</summary>
        public IEnumerable<(Transform t, float len)> DebugCars() { foreach (var c in cars) if (c.t) yield return (c.t, c.len); }

        public void Add(Transform t, bool flat)
        {
            if (!t) return;
            var mf = t.GetComponent<MeshFilter>(); var r = t.GetComponent<MeshRenderer>();
            if (!mf || !mf.sharedMesh || !r) return;
            var s = t.lossyScale; var e = mf.sharedMesh.bounds.size;
            cars.Add(new Car { t = t, r = r, mf = mf, len = Mathf.Max(e.x * s.x, e.z * s.z), flat = flat });
        }

        // 评分和路上的车一样：离车的原点（车底中心）的距离减去车长的 35%（大车远一点也够得着）
        Car Find(Vector3 p, float r, bool skipFlat = false)
        {
            Car best = null; float bd = float.MaxValue;
            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var c = cars[i];
                if (!c.t || !c.t.gameObject.activeInHierarchy) { cars.RemoveAt(i); continue; }
                if (skipFlat && c.flat) continue;
                float d = Vector3.Distance(c.t.position, p) - c.len * 0.35f;
                if (d < r && d < bd) { bd = d; best = c; }
            }
            return best;
        }

        public bool Peek(Vector3 p, float r, out Vector3 at)
        {
            var c = Find(p, r); at = c != null ? c.t.position : default;
            return c != null;
        }
        /// <summary>给抓取预选描边用：最近那辆的网格 / 材质 / 世界矩阵</summary>
        public bool PeekMesh(Vector3 p, float r, out Mesh mesh, out Material mat, out Matrix4x4 m)
        {
            var c = Find(p, r); mesh = c?.mf.sharedMesh; mat = c?.r.sharedMaterial; m = c != null ? c.t.localToWorldMatrix : default;
            return c != null && mesh && mat;
        }

        public Transform Take(Vector3 p, float r)
        {
            var c = Find(p, r); if (c == null) return null;
            Detach(c);
            if (!c.flat) c.mf.sharedMesh = builder.FullCarMesh(c.mf.sharedMesh);   // 拿到眼前：换完整模型（压扁的车已经变形，保持原样）
            c.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            onTake?.Invoke(c.t);
            return c.t;
        }
        /// <summary>压扁用：摘下 p 附近 r 内一辆还没扁的停着的车（从合批里剔出来，原地交给 GameView 压扁）</summary>
        public Transform TakeForFlatten(Vector3 p, float r)
        {
            var c = Find(p, r, true); if (c == null) return null;
            Detach(c);
            return c.t;
        }
        void Detach(Car c)
        {
            cars.Remove(c);
            builder.DetachPart(c.r);
            c.r.enabled = true;
        }
    }
}

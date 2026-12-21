// 局内菜单（11-08 全流程体检补的）：之前一局开始后没法暂停 / 重来 / 回标题，切到系统菜单时封印倒计时还在走。
// 打开：抱拳（一只手握拳、另一只手包住它，或两拳相碰）在胸前停 0.6 秒（拳头上方先画一圈进度，误触看得见，手一分开就取消）；
// 应用失焦（按了系统键 / 摘头显）也会自动打开。菜单是一小张告示纸，打开时定在手心上方不动（方便另一只手去点），
// 游戏暂停；“继续 / 重来 / 回到标题”可以伸手点，也可以看着捏一下。
using UnityEngine;

namespace Monster.Game
{
    public class PalmMenu : MonoBehaviour
    {
        public MonsterInput input; public GameView view; public MonsterGame game; public Camera cam; public int level;
        const float Hold = 0.6f;
        float hold; bool open, needReset; Transform page, ring; Sheet ringSheet; NoticeMenu menu; readonly Pointer ptr = new(); float openT;
        // 12-19 危险操作二次确认防误触：点“重来/回到标题”首次进入确认态（3 秒超时自动取消），再点一次执行
        int confirmIdx = -1; float confirmT;
        NoticeItem retryIt, titleIt;

        void Start()
        {
            if (!cam) cam = Camera.main;
            ptr.input = input; ptr.cam = cam;
            // 进度圈（手心上）
            ring = new GameObject("PalmRing").transform;
            ringSheet = new Sheet(ring, "Ring", 3420);
            ringSheet.Img("doodle_circle", Vector2.zero, 1f, 0, new Color(0.4f, 1f, 0.95f, 0.9f));
            ringSheet.Text("暂停", Ink.Face.Note, new Vector2(-0.32f, -0.72f), 0.42f, Ink.Cyan, 0);
            ring.gameObject.SetActive(false);
            Loc.Changed += Relabel;
        }
        void OnDestroy() { Loc.Changed -= Relabel; if (ring) Destroy(ring.gameObject); if (page) Destroy(page.gameObject); }
        Sheet paperS, grafS; float maxItemW;
        void Relabel() { ringSheet?.Relabel(); paperS?.Relabel(); grafS?.Relabel(); }

        // 按了系统键 / 摘下头显：自动暂停并打开菜单
        void OnApplicationFocus(bool focus) { if (!focus && CanOpen()) Open(); }

        bool CanOpen() => !open && view && !view.paused && game != null && game.result == null;

        void Update()
        {
            if (!cam) return;
            var head = cam.transform.position;
            if (open) { Tick(); return; }
            // 11-12：手势（手心朝自己 / 抱拳）都不可靠 —— 不再用手势打开，改由城市近角的实物暂停钮（PauseButton）打开
            if (ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
        }
        public void OpenFromButton() { if (CanOpen()) Open(); }
#if UNITY_EDITOR
        public void DebugShowConfirmTitle() { if (!open) Open(); ConfirmOrRun(1, () => { }); }
#endif

        void Open() => Open(cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 0.45f + Vector3.down * 0.22f);
        void Open(Vector3 near)
        {
            open = true; openT = 0; hold = 0; view.paused = true;
            MonsterAudio.Play("ui_page");
            var head = cam.transform.position;
            // 定在手心上方、离眼 0.42m 左右、低于视线（胸前）：另一只手伸过来正好点到
            var p = near + Vector3.up * 0.1f; var dir = p - head; float d = dir.magnitude;
            p = head + dir / Mathf.Max(1e-3f, d) * Mathf.Clamp(d, 0.36f, 0.5f);
            p.y = Mathf.Min(p.y, head.y - 0.08f);
            if (MonsterMR.CityTopY > 0) p.y = Mathf.Max(p.y, Mathf.Min(MonsterMR.CityTopY + 0.13f, head.y + 0.05f));   // 菜单纸（约 0.23m 高）下沿在楼顶之上
            page = new GameObject("PalmMenu").transform;
            page.position = p;
            page.rotation = Quaternion.LookRotation(p - head, Vector3.up);
            page.localScale = Vector3.one * 0.001f;
            var paper = new Sheet(page, "Paper", 3430);
            // 12-21 按 paper_notice 原图比例（1175:1600 绝不拉伸）适度加宽纸面，严格按左右版心线量化排版，确保“再点确认回首页”及英文版右侧留足余量
            var pc = new Vector2(0, -0.02f); const float PH = 0.56f, PW = PH * 1175f / 1600f, PR = -2f;
            paper.Img("paper_notice", pc, PH, PR, null, PW);
            float XL(float y) => Sheet.PaperX(pc, PW, PR, Sheet.TextL + 0.008f, y);
            maxItemW = (Sheet.RuleR - Sheet.TextL - 0.036f) * PW;   // 扣掉右版心线外缘与至少 1.5cm 右侧留白
            float barY = Sheet.PaperY(pc, PH, PR, Sheet.BarMid, XL(0.20f));
            paper.Text("暂停", Ink.Face.Corp, new Vector2(XL(barY), barY), 0.032f, Ink.Paper, PR);
            confirmIdx = -1; confirmT = 0;
            menu = new NoticeMenu { page = page };
            const float BtnH = 0.032f;
            NoticeItem AddBtn(string label, float y, System.Action act)
            {
                var it = new NoticeItem(paper, label, new Vector2(XL(y), y), BtnH, maxItemW, act, PR);
                paper.Fit(it.text, maxItemW);
                menu.items.Add(it);
                return it;
            }
            AddBtn("继续", 0.072f, Close);
            retryIt = AddBtn("重来", -0.020f, () => ConfirmOrRun(0, () => MonsterMR.Restart(level)));
            titleIt = AddBtn("返回首页", -0.112f, () => ConfirmOrRun(1, () => MonsterMR.Restart(-1)));
            var graf = new Sheet(page, "Graffiti", 3440);
            graf.Img("doodle_jelly2", new Vector2(pc.x + PW * 0.34f, -0.22f), 0.078f, 10);
            paperS = paper; grafS = graf; paper.Relabel(); graf.Relabel();
            MonsterAudio.Ambience(false);
        }

        void SetItemLabel(NoticeItem it, string zh, Color? col = null)
        {
            if (it == null || paperS == null) return;
            it.zh = zh;
            it.baseColor = col;
            foreach (var l in paperS.labels) if (l.t == it.text) { l.zh = zh; l.fitW = maxItemW; l.Apply(); break; }
            if (col.HasValue && it.text) it.text.color = col.Value;
        }
        void ResetConfirm()
        {
            confirmIdx = -1; confirmT = 0;
            SetItemLabel(retryIt, "重来", null);
            SetItemLabel(titleIt, "返回首页", null);
        }
        void ConfirmOrRun(int idx, System.Action act)
        {
            if (confirmIdx == idx) { act(); return; }
            ResetConfirm();
            confirmIdx = idx; confirmT = 3.2f;
            if (idx == 0) SetItemLabel(retryIt, "再点确认重来", Ink.Pink);
            else SetItemLabel(titleIt, "再点确认回首页", Ink.Pink);
        }

        void Tick()
        {
            // 打开时中途出错（或场景重建把纸页销毁）：菜单不完整就复位，别每帧报错把游戏卡在暂停里
            if (menu == null || !page) { open = false; view.paused = false; if (page) Destroy(page.gameObject); return; }
            float dt = Time.deltaTime; openT += dt;
            if (confirmIdx >= 0) { confirmT -= dt; if (confirmT <= 0) ResetConfirm(); }
            float x = Mathf.Clamp01(openT / 0.3f); const float c = 1.7f;
            float e = Mathf.Max(0.001f, 1 + (c + 1) * Mathf.Pow(x - 1, 3) + c * Mathf.Pow(x - 1, 2));
            page.localScale = Vector3.one * 0.48f * e;
            ptr.Update();
            if (openT > 0.35f) menu.Tick(dt, ptr);
        }

        public void Close()
        {
            open = false; needReset = true; view.paused = false;
            MonsterAudio.Ambience(true);
            if (page) Destroy(page.gameObject);
        }
    }
}

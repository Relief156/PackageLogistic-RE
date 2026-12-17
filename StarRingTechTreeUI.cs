using HarmonyLib;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PackageLogistic
{
    internal static class StarRingTechTreeUI
    {
        public const int StarRingPage = 2;
        private const int MineralTileCols = 4;
        private const int MineralTileRows = 3;
        private const int MineralTileCount = MineralTileCols * MineralTileRows;
        private const float ConfirmTimeoutSec = 4.5f;

        private class TierCardUI
        {
            public Image borderImage;
            public Image bgImage;
            public Image iconImage;
            public Text titleText;
            public Text statusText;
            public Text reqText;
            public Text descText;
            public Image barFill;
            public Text progressText;
            public Button paveButton;
            public Image paveBtnBg;
            public Text paveBtnText;
        }

        private class PowerTileUI
        {
            public Image borderImage;
            public Text labelText;
            public Text valueText;
            public Text subText;
        }

        private class MineralTileUI
        {
            public GameObject root;
            public Image borderImage;
            public Image bgImage;
            public Image iconImage;
            public Text nameText;
            public Text countText;
            public Text detailText;
        }

        private static UITechTree boundTree;
        private static Button tabButton2;
        private static Text tabButtonText2;
        private static Image tabButtonBar2;
        private static bool sandboxBtnShifted;

        private static GameObject panelRoot;
        private static Font titleFont;
        private static Font bodyFont;

        // 顶部状态栏
        private static Text headerStatusText;
        private static Text modeToggleBtnText;
        private static Image modeToggleBtnBg;
        private static Button clearPrebuildBtn;
        private static Image clearPrebuildBtnBg;
        private static Text clearPrebuildBtnText;

        private static Text planetNameText;
        private static Text ringLevelText;
        private static Text ringCompletionText;

        // 左侧 360° 雷达
        private static RawImage ringRadarImage;
        private static Texture2D ringRadarTex;
        private static int lastRadarSignature = int.MinValue;
        private static Text radarSummaryText;

        // 右侧上：三级星环卡片
        private static readonly TierCardUI[] tierCards = new TierCardUI[3];
        private static readonly Text[] connectorArrows = new Text[2];

        // 右侧中：电网与无线输电监控
        private static Text actionFeedbackText;
        private static float actionFeedbackExpireTime = -1f;
        private static readonly PowerTileUI[] powerTiles = new PowerTileUI[4];

        // 右侧下：矿物覆盖与采矿实况
        private static Text mineralSummaryText;
        private static Text mineralEmptyText;
        private static readonly MineralTileUI[] mineralTiles = new MineralTileUI[MineralTileCount];

        // 交互状态
        private static int selectedPlanetId = 0;
        private static float lastRefreshTime = -10f;
        private static int confirmTier = 0;
        private static int confirmPlanetId = 0;
        private static float confirmExpireTime = -1f;
        private static bool confirmClearPending = false;
        private static float confirmClearExpireTime = -1f;

        // 配色方案
        private static readonly Color ColConsoleBg = new Color(0.05f, 0.09f, 0.14f, 0.96f);
        private static readonly Color ColSectionBg = new Color(0.06f, 0.11f, 0.18f, 0.94f);
        private static readonly Color ColCardIdle = new Color(0.08f, 0.13f, 0.20f, 0.96f);
        private static readonly Color ColCardActive = new Color(0.07f, 0.17f, 0.26f, 0.96f);
        private static readonly Color ColCardDone = new Color(0.06f, 0.21f, 0.22f, 0.96f);
        private static readonly Color ColBorderIdle = new Color(0.24f, 0.34f, 0.45f, 0.85f);
        private static readonly Color ColLv1 = new Color(0.22f, 0.80f, 1.00f, 1f);
        private static readonly Color ColLv2 = new Color(1.00f, 0.78f, 0.22f, 1f);
        private static readonly Color ColLv3 = new Color(0.32f, 0.96f, 0.64f, 1f);
        private static readonly Color ColPending = new Color(0.55f, 0.88f, 1.00f, 0.88f);
        private static readonly Color ColWarn = new Color(1.00f, 0.56f, 0.28f, 1f);
        private static readonly Color ColDanger = new Color(1.00f, 0.36f, 0.36f, 1f);
        private static readonly Color ColUncovered = new Color(0.15f, 0.20f, 0.27f, 0.92f);
        private static readonly Color ColTextMain = new Color(0.93f, 0.97f, 1.00f, 1f);
        private static readonly Color ColTextSub = new Color(0.68f, 0.80f, 0.90f, 1f);
        private static readonly Color ColTextMuted = new Color(0.50f, 0.60f, 0.70f, 1f);

        private static void ResolveFonts(UITechTree tree)
        {
            Font fallback = Resources.GetBuiltinResource<Font>("Arial.ttf");
            titleFont = (tree != null && tree.tabButtonText0 != null && tree.tabButtonText0.font != null)
                ? tree.tabButtonText0.font
                : fallback;

            Font cleanBody = null;
            if (UIRoot.instance != null && UIRoot.instance.uiGame != null)
            {
                if (UIRoot.instance.uiGame.assemblerWindow != null
                    && UIRoot.instance.uiGame.assemblerWindow.stateText != null
                    && UIRoot.instance.uiGame.assemblerWindow.stateText.font != null)
                {
                    cleanBody = UIRoot.instance.uiGame.assemblerWindow.stateText.font;
                }
            }
            bodyFont = cleanBody != null ? cleanBody : titleFont;
        }

        private static void EnsureInitialized(UITechTree tree)
        {
            if (tree == null || tree.tabButton0 == null || tree.tabButton1 == null || tree.graphGroup0 == null)
                return;

            if (ReferenceEquals(boundTree, tree) && tabButton2 != null && panelRoot != null)
                return;

            CleanupUI();
            boundTree = tree;
            sandboxBtnShifted = false;
            ResolveFonts(tree);

            CreateStarRingTab(tree);
            CreateStarRingPanel(tree);
            UpdateTabVisuals(tree);
        }

        private static void CleanupUI()
        {
            if (tabButton2 != null)
            {
                UnityEngine.Object.Destroy(tabButton2.gameObject);
                tabButton2 = null;
                tabButtonText2 = null;
                tabButtonBar2 = null;
            }
            if (panelRoot != null)
            {
                UnityEngine.Object.Destroy(panelRoot);
                panelRoot = null;
            }
            if (ringRadarTex != null)
            {
                UnityEngine.Object.Destroy(ringRadarTex);
                ringRadarTex = null;
            }
            lastRadarSignature = int.MinValue;
            boundTree = null;
            ResetConfirmStates();
        }

        private static void ResetConfirmStates()
        {
            confirmTier = 0;
            confirmPlanetId = 0;
            confirmExpireTime = -1f;
            confirmClearPending = false;
            confirmClearExpireTime = -1f;
        }

        private static void CreateStarRingTab(UITechTree tree)
        {
            GameObject clone = UnityEngine.Object.Instantiate(tree.tabButton1.gameObject, tree.tabButton1.transform.parent);
            clone.name = "tab-button-starring";
            tabButton2 = clone.GetComponent<Button>();

            tabButton2.onClick = new Button.ButtonClickedEvent();
            tabButton2.onClick.AddListener(() =>
            {
                if (boundTree != null)
                {
                    boundTree.page = StarRingPage;
                }
            });

            RectTransform rt0 = tree.tabButton0.GetComponent<RectTransform>();
            RectTransform rt1 = tree.tabButton1.GetComponent<RectTransform>();
            RectTransform rt2 = clone.GetComponent<RectTransform>();
            Vector2 delta = new Vector2(160f, 0f);
            if (rt0 != null && rt1 != null && rt2 != null)
            {
                delta = rt1.anchoredPosition - rt0.anchoredPosition;
                if (delta.sqrMagnitude < 10f)
                {
                    delta = new Vector2(160f, 0f);
                }
                rt2.anchoredPosition = rt1.anchoredPosition + delta;
            }

            // 沙盒模式「一键解锁」按钮原本位于 tabButton1 右侧，向后再右移一格避免与「星环」页签重叠
            if (!sandboxBtnShifted && tree.sandbox1KeyUnlockButton != null)
            {
                RectTransform sbRt = tree.sandbox1KeyUnlockButton.GetComponent<RectTransform>();
                if (sbRt != null)
                {
                    sbRt.anchoredPosition += delta;
                    sandboxBtnShifted = true;
                }
            }

            Localizer[] localizers = clone.GetComponentsInChildren<Localizer>(true);
            for (int i = 0; i < localizers.Length; i++)
            {
                if (localizers[i] != null)
                {
                    localizers[i].enabled = false;
                    UnityEngine.Object.DestroyImmediate(localizers[i]);
                }
            }

            tabButtonText2 = clone.GetComponentInChildren<Text>(true);
            if (tabButtonText2 != null)
            {
                tabButtonText2.text = "星环";
            }

            string barName = tree.tabButtonBar1 != null ? tree.tabButtonBar1.name : "";
            Image[] imgs = clone.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                if (!string.IsNullOrEmpty(barName) && imgs[i].name == barName)
                {
                    tabButtonBar2 = imgs[i];
                    break;
                }
            }
            if (tabButtonBar2 == null && imgs.Length > 0)
            {
                tabButtonBar2 = imgs[imgs.Length - 1];
            }
        }

        private static RectTransform CreateStretchRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        private static Image CreateStretchImage(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            RectTransform rt = CreateStretchRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private static Image CreateImage(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private static Text CreateText(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 pos,
            Vector2 size,
            string content,
            int fontSize,
            TextAnchor align,
            Color color,
            FontStyle style = FontStyle.Normal,
            bool useTitleFont = false)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Text txt = rt.gameObject.AddComponent<Text>();
            txt.font = useTitleFont ? titleFont : bodyFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.fontStyle = style;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private static Text CreateStretchText(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            string content,
            int fontSize,
            TextAnchor align,
            Color color,
            FontStyle style = FontStyle.Normal,
            bool useTitleFont = false)
        {
            RectTransform rt = CreateStretchRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            Text txt = rt.gameObject.AddComponent<Text>();
            txt.font = useTitleFont ? titleFont : bodyFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.fontStyle = style;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.raycastTarget = false;
            return txt;
        }

        private static Button CreateActionButton(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 pos,
            Vector2 size,
            string label,
            int fontSize,
            Color bgColor,
            Action onClick,
            out Text labelText,
            out Image bgImg)
        {
            bgImg = CreateImage(name, parent, anchorMin, anchorMax, pivot, pos, size, bgColor);
            Button btn = bgImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.disabledColor = new Color(0.55f, 0.58f, 0.62f, 0.85f);
            btn.colors = cb;
            btn.onClick.AddListener(() =>
            {
                if (onClick != null) onClick();
            });

            labelText = CreateStretchText("Label", bgImg.transform, Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f), label, fontSize, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold, false);
            return btn;
        }

        private static Button CreateStretchButton(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            string label,
            int fontSize,
            Color bgColor,
            Action onClick,
            out Text labelText,
            out Image bgImg)
        {
            bgImg = CreateStretchImage(name, parent, anchorMin, anchorMax, offsetMin, offsetMax, bgColor);
            Button btn = bgImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.disabledColor = new Color(0.52f, 0.56f, 0.62f, 0.82f);
            btn.colors = cb;
            btn.onClick.AddListener(() =>
            {
                if (onClick != null) onClick();
            });

            labelText = CreateStretchText("Label", bgImg.transform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f), label, fontSize, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold, false);
            return btn;
        }

        private static void CreateStarRingPanel(UITechTree tree)
        {
            Transform parent = tree.graphGroup0.parent;
            panelRoot = new GameObject("star-ring-tech-panel");
            panelRoot.transform.SetParent(parent, false);

            int graphIdx = tree.graphGroup0.GetSiblingIndex();
            if (tree.graphGroup1 != null && tree.graphGroup1.parent == parent)
            {
                graphIdx = Math.Max(graphIdx, tree.graphGroup1.GetSiblingIndex());
            }
            panelRoot.transform.SetSiblingIndex(graphIdx + 1);

            RectTransform rootRt = panelRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            Image rootBg = panelRoot.AddComponent<Image>();
            rootBg.color = new Color(0.03f, 0.06f, 0.11f, 0.78f);
            rootBg.raycastTarget = false;

            // 全屏自适应总控台外框（顶部留给页签与暂停栏，底部留给 ESC 返回按钮）
            Image consoleOuter = CreateStretchImage("ConsoleOuter", panelRoot.transform, Vector2.zero, Vector2.one, new Vector2(24f, 46f), new Vector2(-24f, -72f), new Color(0.16f, 0.42f, 0.60f, 0.72f));
            Image consoleBg = CreateStretchImage("ConsoleBg", consoleOuter.transform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f), ColConsoleBg);
            CreateImage("TopAccentLine", consoleBg.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), ColLv1);

            // ========== 顶部总览栏（高 104px） ==========
            Image topBar = CreateStretchImage("TopBar", consoleBg.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -104f), new Vector2(0f, -3f), new Color(0.07f, 0.13f, 0.21f, 0.96f));

            // 第一行：主标题（保留科技字体）+ 限制模式按钮 + 清除虚影按钮
            CreateText("Title", topBar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -8f), new Vector2(560f, 36f), "星环工程总控台 · STAR RING CONSOLE", 24, TextAnchor.MiddleLeft, ColLv1, FontStyle.Bold, true);
            headerStatusText = CreateStretchText("HeaderStatus", topBar.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -58f), new Vector2(-410f, -40f), "", 14, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Normal, false);

            CreateActionButton("ModeToggleBtn", topBar.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -10f), new Vector2(226f, 36f), "星环限制模式：未启用", 15, new Color(0.28f, 0.26f, 0.28f, 0.95f), ToggleStarRingMode, out modeToggleBtnText, out modeToggleBtnBg);
            clearPrebuildBtn = CreateActionButton("ClearPrebuildBtn", topBar.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-258f, -10f), new Vector2(156f, 36f), "清除待建虚影", 14, new Color(0.45f, 0.20f, 0.18f, 0.95f), OnClearPrebuildsClicked, out clearPrebuildBtnText, out clearPrebuildBtnBg);
            clearPrebuildBtn.gameObject.SetActive(false);

            // 第二行：星球切换 + 当前星环等级与满圈徽章
            Text dummyTxt;
            Image dummyBg;
            CreateActionButton("PrevPlanetBtn", topBar.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(22f, 8f), new Vector2(106f, 32f), "< 上一颗", 14, new Color(0.14f, 0.26f, 0.40f, 0.96f), () => CyclePlanet(-1), out dummyTxt, out dummyBg);
            planetNameText = CreateText("PlanetName", topBar.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(136f, 8f), new Vector2(260f, 32f), "当前星球", 17, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold, false);
            CreateActionButton("NextPlanetBtn", topBar.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(404f, 8f), new Vector2(106f, 32f), "下一颗 >", 14, new Color(0.14f, 0.26f, 0.40f, 0.96f), () => CyclePlanet(1), out dummyTxt, out dummyBg);
            CreateActionButton("LocalPlanetBtn", topBar.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(520f, 8f), new Vector2(104f, 32f), "当前星球", 14, new Color(0.12f, 0.34f, 0.44f, 0.96f), SelectLocalPlanet, out dummyTxt, out dummyBg);

            ringLevelText = CreateText("RingLevel", topBar.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-280f, 8f), new Vector2(280f, 32f), "当前星环等级：Lv.0", 17, TextAnchor.MiddleRight, ColLv2, FontStyle.Bold, false);
            ringCompletionText = CreateText("RingCompletion", topBar.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-20f, 8f), new Vector2(246f, 32f), "未拉满一圈", 16, TextAnchor.MiddleRight, ColTextSub, FontStyle.Bold, false);

            // ========== 主体双栏区域 ==========
            RectTransform bodyArea = CreateStretchRect("BodyArea", consoleBg.transform, Vector2.zero, Vector2.one, new Vector2(16f, 14f), new Vector2(-16f, -116f));

            // ----- 左栏（30% 宽）：360° 赤道全息星图 & 覆盖摘要 -----
            Image leftPanel = CreateStretchImage("LeftRadarPanel", bodyArea, new Vector2(0f, 0f), new Vector2(0.295f, 1f), Vector2.zero, new Vector2(-6f, 0f), ColSectionBg);
            CreateImage("LeftBorderTop", leftPanel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f), new Color(0.22f, 0.78f, 1.0f, 0.65f));

            CreateStretchText("RadarTitle", leftPanel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -38f), new Vector2(-16f, -10f), "360° 赤道星环全息星图", 18, TextAnchor.MiddleLeft, ColLv1, FontStyle.Bold, false);
            CreateStretchText("RadarSub", leftPanel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -60f), new Vector2(-16f, -38f), "赤道纬度 ±5° · 高度 ≥10 格（外缘亮蓝 = 待无人机建造虚影）", 12, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Normal, false);

            // 自适应正方形雷达容器（任何屏幕比例都不变形）
            RectTransform radarBox = CreateStretchRect("RadarSquareBox", leftPanel.transform, new Vector2(0.05f, 0.28f), new Vector2(0.95f, 0.89f), Vector2.zero, Vector2.zero);
            ringRadarTex = new Texture2D(380, 380, TextureFormat.ARGB32, false);
            ringRadarTex.filterMode = FilterMode.Bilinear;
            RectTransform radarRt = CreateStretchRect("RingRadar", radarBox, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            ringRadarImage = radarRt.gameObject.AddComponent<RawImage>();
            ringRadarImage.texture = ringRadarTex;
            AspectRatioFitter arf = radarRt.gameObject.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            arf.aspectRatio = 1f;

            // 图例与摘要信息
            Image radarFooter = CreateStretchImage("RadarFooter", leftPanel.transform, new Vector2(0f, 0f), new Vector2(1f, 0.26f), new Vector2(12f, 12f), new Vector2(-12f, -4f), new Color(0.04f, 0.08f, 0.13f, 0.92f));
            CreateStretchText("RadarLegend", radarFooter.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -28f), new Vector2(-12f, -6f),
                "<color=#38CCFF>■ 1级物流</color>   <color=#FFC738>■ 2级输电</color>   <color=#52F5A3>■ 3级采矿</color>   <color=#8CE0FF>■ 虚影待建</color>",
                13, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Bold, false);
            radarSummaryText = CreateStretchText("RadarSummary", radarFooter.transform, Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, -32f), "", 14, TextAnchor.UpperLeft, ColTextMain, FontStyle.Normal, false);

            // ----- 右栏（70.5% 宽）：三层分区（上：3级星环卡片 / 中：电网监控 / 下：矿物覆盖清单） -----
            RectTransform rightArea = CreateStretchRect("RightMainArea", bodyArea, new Vector2(0.295f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);

            // === 右上（占 44% 高度）：三级星环科技节点卡片 + 一键虚影铺设 ===
            RectTransform cardsBand = CreateStretchRect("TierCardsBand", rightArea, new Vector2(0f, 0.56f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            BuildTierCards(cardsBand);

            // === 右中（占 20% 高度）：实时电网与无线输电监控 ===
            Image powerBand = CreateStretchImage("PowerTelemetryBand", rightArea, new Vector2(0f, 0.35f), new Vector2(1f, 0.545f), Vector2.zero, Vector2.zero, ColSectionBg);
            BuildPowerBand(powerBand.transform);

            // === 右下（占 34% 高度）：矿物覆盖与自动采矿实况 ===
            Image mineralBand = CreateStretchImage("MineralCoverageBand", rightArea, new Vector2(0f, 0f), new Vector2(1f, 0.335f), Vector2.zero, Vector2.zero, ColSectionBg);
            BuildMineralBand(mineralBand.transform);

            panelRoot.SetActive(false);
        }

        private static void BuildTierCards(RectTransform cardsBand)
        {
            string[] titles = new string[]
            {
                "星环 I · 物质传输环",
                "星环 II · 轨道输电环",
                "星环 III · 行星采矿环"
            };
            string[] reqs = new string[]
            {
                "条件：赤道 10 格高及以上 · 1级及以上传送带",
                "条件：赤道 10 格高及以上 · 2级及以上传送带",
                "条件：赤道 10 格高及以上 · 3级传送带"
            };
            string[] descs = new string[]
            {
                "解锁覆盖经度范围内（全纬度）的物流背包远程收发物品能力。拉满 360° 一圈即完成一级星环构筑。",
                "在远程收发基础上，为覆盖经度内的用电建筑提供无线输电，免电线杆，负荷由星球主电网承担。",
                "在远程收发与无线输电基础上，自动开采覆盖经度内全部矿脉（遵循采矿科技速度与消耗），并满速采集星球海洋水/硫酸（直接补满当前堆叠）。"
            };
            int[] beltProtoIds = new int[] { 2001, 2002, 2003 };
            Color[] tierColors = new Color[] { ColLv1, ColLv2, ColLv3 };
            float[] xMin = new float[] { 0.000f, 0.342f, 0.684f };
            float[] xMax = new float[] { 0.316f, 0.658f, 1.000f };

            for (int i = 0; i < 3; i++)
            {
                int tierNum = i + 1;
                TierCardUI card = new TierCardUI();
                card.borderImage = CreateStretchImage("TierCardBorder_" + i, cardsBand, new Vector2(xMin[i], 0f), new Vector2(xMax[i], 1f), Vector2.zero, Vector2.zero, ColBorderIdle);
                card.bgImage = CreateStretchImage("TierCardBg_" + i, card.borderImage.transform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f), ColCardIdle);

                Image iconBg = CreateImage("IconBg", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(54f, 54f), new Color(0.04f, 0.08f, 0.13f, 0.96f));
                card.iconImage = CreateStretchImage("Icon", iconBg.transform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f), Color.white);
                ItemProto beltProto = LDB.items != null ? LDB.items.Select(beltProtoIds[i]) : null;
                if (beltProto != null && beltProto.iconSprite != null)
                {
                    card.iconImage.sprite = beltProto.iconSprite;
                }
                else
                {
                    card.iconImage.color = tierColors[i];
                }

                card.titleText = CreateStretchText("Title", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(78f, -40f), new Vector2(-12f, -12f), titles[i], 18, TextAnchor.MiddleLeft, tierColors[i], FontStyle.Bold, false);
                card.statusText = CreateStretchText("Status", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(78f, -66f), new Vector2(-12f, -42f), "状态：未激活", 14, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Bold, false);

                card.reqText = CreateStretchText("Req", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -94f), new Vector2(-14f, -72f), reqs[i], 13, TextAnchor.MiddleLeft, new Color(0.86f, 0.92f, 0.98f, 1f), FontStyle.Normal, false);
                card.descText = CreateStretchText("Desc", card.bgImage.transform, Vector2.zero, Vector2.one, new Vector2(14f, 96f), new Vector2(-14f, -98f), descs[i], 14, TextAnchor.UpperLeft, ColTextSub, FontStyle.Normal, false);

                // 进度条 + 进度文字
                Image barBg = CreateStretchImage("BarBg", card.bgImage.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 76f), new Vector2(-14f, 90f), new Color(0.03f, 0.06f, 0.10f, 1f));
                card.barFill = CreateStretchImage("BarFill", barBg.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero, tierColors[i]);
                card.progressText = CreateStretchText("Progress", card.bgImage.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 52f), new Vector2(-14f, 74f), "经度覆盖：0° / 360° (0.0%)", 13, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold, false);

                // 底部一键自动铺设（虚影，无人机填充）按钮
                card.paveButton = CreateStretchButton(
                    "AutoPaveBtn_" + tierNum,
                    card.bgImage.transform,
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(14f, 10f),
                    new Vector2(-14f, 46f),
                    string.Format("自动铺设 {0}级星环虚影（无人机建）", tierNum),
                    14,
                    new Color(0.10f, 0.30f, 0.44f, 0.96f),
                    () => OnPaveTierClicked(tierNum),
                    out card.paveBtnText,
                    out card.paveBtnBg);

                tierCards[i] = card;
            }

            // 卡片之间的连接箭头
            float[] arrowMin = new float[] { 0.316f, 0.658f };
            float[] arrowMax = new float[] { 0.342f, 0.684f };
            for (int i = 0; i < 2; i++)
            {
                connectorArrows[i] = CreateStretchText("Connector_" + i, cardsBand, new Vector2(arrowMin[i], 0.40f), new Vector2(arrowMax[i], 0.65f), Vector2.zero, Vector2.zero, "▶", 20, TextAnchor.MiddleCenter, ColBorderIdle, FontStyle.Bold, false);
            }
        }

        private static void BuildPowerBand(Transform bandRoot)
        {
            CreateImage("PowerTopLine", bandRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f), new Color(1.00f, 0.78f, 0.22f, 0.65f));
            CreateStretchText("PowerHeader", bandRoot, new Vector2(0f, 1f), new Vector2(0.45f, 1f), new Vector2(14f, -32f), new Vector2(0f, -6f), "当前星球电网与 2 级星环无线输电实况", 15, TextAnchor.MiddleLeft, ColLv2, FontStyle.Bold, false);
            actionFeedbackText = CreateStretchText("ActionFeedback", bandRoot, new Vector2(0.45f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(-14f, -6f), "", 13, TextAnchor.MiddleRight, ColLv3, FontStyle.Bold, false);

            string[] labels = new string[]
            {
                "星球总发电 / 总耗电",
                "主电网供电率与储能",
                "2级星环无线输电负荷",
                "全星用电设施覆盖"
            };

            float step = 0.25f;
            for (int i = 0; i < 4; i++)
            {
                PowerTileUI tile = new PowerTileUI();
                float leftOff = i == 0 ? 12f : 5f;
                float rightOff = i == 3 ? -12f : -5f;
                tile.borderImage = CreateStretchImage("PowerTileBorder_" + i, bandRoot, new Vector2(i * step, 0f), new Vector2((i + 1) * step, 1f), new Vector2(leftOff, 10f), new Vector2(rightOff, -36f), ColBorderIdle);
                Image inner = CreateStretchImage("PowerTileBg_" + i, tile.borderImage.transform, Vector2.zero, Vector2.one, new Vector2(1.5f, 1.5f), new Vector2(-1.5f, -1.5f), new Color(0.05f, 0.09f, 0.15f, 0.96f));

                tile.labelText = CreateStretchText("Label", inner.transform, new Vector2(0f, 0.68f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -4f), labels[i], 12, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Normal, false);
                tile.valueText = CreateStretchText("Value", inner.transform, new Vector2(0f, 0.30f), new Vector2(1f, 0.70f), new Vector2(10f, 0f), new Vector2(-10f, 0f), "--", 18, TextAnchor.MiddleLeft, ColTextMain, FontStyle.Bold, false);
                tile.subText = CreateStretchText("Sub", inner.transform, new Vector2(0f, 0f), new Vector2(1f, 0.32f), new Vector2(10f, 4f), new Vector2(-10f, 0f), "--", 12, TextAnchor.MiddleLeft, ColTextMuted, FontStyle.Normal, false);
                powerTiles[i] = tile;
            }
        }

        private static void BuildMineralBand(Transform bandRoot)
        {
            CreateImage("MineralTopLine", bandRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f), new Color(0.32f, 0.96f, 0.64f, 0.65f));
            CreateStretchText("MineralHeader", bandRoot, new Vector2(0f, 1f), new Vector2(0.36f, 1f), new Vector2(14f, -34f), new Vector2(0f, -6f), "星球矿脉覆盖与 3 级自动采矿清单", 15, TextAnchor.MiddleLeft, ColLv3, FontStyle.Bold, false);
            mineralSummaryText = CreateStretchText("MineralSummary", bandRoot, new Vector2(0.35f, 1f), new Vector2(1f, 1f), new Vector2(0f, -34f), new Vector2(-14f, -6f), "", 13, TextAnchor.MiddleRight, ColTextMain, FontStyle.Bold, false);

            RectTransform gridArea = CreateStretchRect("MineralGrid", bandRoot, Vector2.zero, Vector2.one, new Vector2(12f, 10f), new Vector2(-12f, -38f));
            mineralEmptyText = CreateStretchText("MineralEmpty", gridArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, "当前星球未检测到活跃矿脉。", 15, TextAnchor.MiddleCenter, ColTextMuted, FontStyle.Normal, false);

            float colW = 1f / MineralTileCols;
            float rowH = 1f / MineralTileRows;

            for (int r = 0; r < MineralTileRows; r++)
            {
                for (int c = 0; c < MineralTileCols; c++)
                {
                    int idx = r * MineralTileCols + c;
                    float yMax = 1f - r * rowH;
                    float yMin = 1f - (r + 1) * rowH;
                    float xMin = c * colW;
                    float xMax = (c + 1) * colW;

                    MineralTileUI tile = new MineralTileUI();
                    tile.borderImage = CreateStretchImage("MineralTile_" + idx, gridArea, new Vector2(xMin, yMin), new Vector2(xMax, yMax), new Vector2(4f, 4f), new Vector2(-4f, -4f), ColBorderIdle);
                    tile.root = tile.borderImage.gameObject;
                    tile.bgImage = CreateStretchImage("Bg", tile.borderImage.transform, Vector2.zero, Vector2.one, new Vector2(1.5f, 1.5f), new Vector2(-1.5f, -1.5f), new Color(0.05f, 0.10f, 0.16f, 0.96f));

                    Image iconWrap = CreateImage("IconWrap", tile.bgImage.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(36f, 36f), new Color(0.03f, 0.06f, 0.10f, 0.95f));
                    tile.iconImage = CreateStretchImage("Icon", iconWrap.transform, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f), Color.white);

                    tile.nameText = CreateStretchText("Name", tile.bgImage.transform, new Vector2(0f, 0.50f), new Vector2(0.58f, 1f), new Vector2(52f, 0f), new Vector2(0f, -4f), "", 14, TextAnchor.MiddleLeft, ColTextMain, FontStyle.Bold, false);
                    tile.countText = CreateStretchText("Count", tile.bgImage.transform, new Vector2(0.56f, 0.50f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-8f, -4f), "", 13, TextAnchor.MiddleRight, ColLv3, FontStyle.Bold, false);
                    tile.detailText = CreateStretchText("Detail", tile.bgImage.transform, new Vector2(0f, 0f), new Vector2(1f, 0.50f), new Vector2(52f, 4f), new Vector2(-8f, 0f), "", 12, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Normal, false);

                    tile.root.SetActive(false);
                    mineralTiles[idx] = tile;
                }
            }
        }

        private static void SetActionFeedback(string msg, bool isWarning = false)
        {
            if (actionFeedbackText != null)
            {
                actionFeedbackText.text = msg;
                actionFeedbackText.color = isWarning ? ColWarn : ColLv3;
            }
            actionFeedbackExpireTime = Time.unscaledTime + 8.0f;
            if (!string.IsNullOrEmpty(msg))
            {
                UIRealtimeTip.Popup(msg, false, 0);
            }
        }

        private static void OnPaveTierClicked(int tier)
        {
            float now = Time.unscaledTime;
            StarRingAutoPaver.PavePlanSummary plan = StarRingAutoPaver.EvaluatePlan(selectedPlanetId, tier);
            if (!plan.canExecute)
            {
                ResetConfirmStates();
                SetActionFeedback(string.IsNullOrEmpty(plan.blockReason) ? "当前无法铺设" : plan.blockReason, true);
                RefreshPanel(true);
                return;
            }

            if (confirmTier == tier && confirmPlanetId == selectedPlanetId && now <= confirmExpireTime)
            {
                ResetConfirmStates();
                string msg;
                bool ok = StarRingAutoPaver.ExecutePavePrebuilds(selectedPlanetId, tier, out msg);
                SetActionFeedback(msg, !ok);
                RefreshPanel(true);
            }
            else
            {
                confirmTier = tier;
                confirmPlanetId = selectedPlanetId;
                confirmExpireTime = now + ConfirmTimeoutSec;
                confirmClearPending = false;
                RefreshPanel(true);
            }
        }

        private static void OnClearPrebuildsClicked()
        {
            float now = Time.unscaledTime;
            if (confirmClearPending && now <= confirmClearExpireTime)
            {
                ResetConfirmStates();
                int removed = StarRingAutoPaver.ClearPendingRingPrebuilds(selectedPlanetId);
                if (removed > 0)
                {
                    SetActionFeedback(string.Format("已清除赤道星环待建虚影 {0} 格", removed), false);
                }
                else
                {
                    SetActionFeedback("当前星球没有可清除的待建星环虚影", true);
                }
                RefreshPanel(true);
            }
            else
            {
                confirmClearPending = true;
                confirmClearExpireTime = now + ConfirmTimeoutSec;
                confirmTier = 0;
                RefreshPanel(true);
            }
        }

        private static void ToggleStarRingMode()
        {
            if (PackageLogistic.Instance != null && PackageLogistic.Instance.starRingMode != null)
            {
                PackageLogistic.Instance.starRingMode.Value = !PackageLogistic.Instance.starRingMode.Value;
                StarRingManager.RefreshAllPlanetsIfNeeded(true);
                RefreshPanel(true);
            }
        }

        private static void SelectLocalPlanet()
        {
            if (GameMain.localPlanet != null && GameMain.localPlanet.type != EPlanetType.Gas)
            {
                selectedPlanetId = GameMain.localPlanet.id;
            }
            ResetConfirmStates();
            RefreshPanel(true);
        }

        private static void CyclePlanet(int delta)
        {
            List<PlanetStarRingData> all = StarRingManager.GetAllNonGasPlanetSnapshots();
            if (all.Count == 0)
                return;

            int idx = all.FindIndex(p => p.planetId == selectedPlanetId);
            if (idx < 0) idx = 0;
            else idx = (idx + delta + all.Count) % all.Count;

            selectedPlanetId = all[idx].planetId;
            ResetConfirmStates();
            RefreshPanel(true);
        }

        private static void SuppressOverlappingTechTreeHud(UITechTree tree)
        {
            if (tree == null) return;
            if (tree.graphGroup0 != null) tree.graphGroup0.gameObject.SetActive(false);
            if (tree.graphGroup1 != null) tree.graphGroup1.gameObject.SetActive(false);
            if (tree.dataValueGroup != null) tree.dataValueGroup.gameObject.SetActive(false);
            if (tree.propertyGroup != null) tree.propertyGroup.gameObject.SetActive(false);
            if (tree.showPropertyRect != null) tree.showPropertyRect.gameObject.SetActive(false);
            if (tree.sandbox1KeyUnlockButton != null) tree.sandbox1KeyUnlockButton.gameObject.SetActive(false);
        }

        private static void RestoreTechTreeHud(UITechTree tree)
        {
            if (tree == null) return;
            if (tree.showPropertyRect != null) tree.showPropertyRect.gameObject.SetActive(true);
            if (tree.propertyGroup != null) tree.propertyGroup.gameObject.SetActive(UITechTree.showProperty);
            if (tree.sandbox1KeyUnlockButton != null) tree.sandbox1KeyUnlockButton.gameObject.SetActive(GameMain.sandboxToolsEnabled);
        }

        private static void UpdateTabVisuals(UITechTree tree)
        {
            if (tree == null || tabButton2 == null)
                return;

            bool isStarRing = (tree.page == StarRingPage);
            int activeFont = Localization.isCJK ? 40 : 26;
            int inactiveFont = Localization.isCJK ? 26 : 22;

            tabButton2.interactable = !isStarRing;
            if (tabButtonText2 != null)
            {
                tabButtonText2.text = "星环";
                tabButtonText2.raycastTarget = !isStarRing;
                tabButtonText2.color = isStarRing ? tree.pageActiveColor : tree.pageDeactiveColor;
                tabButtonText2.resizeTextMaxSize = isStarRing ? activeFont : inactiveFont;
                tabButtonText2.fontSize = isStarRing ? activeFont : inactiveFont;
            }
            if (tabButtonBar2 != null)
            {
                tabButtonBar2.color = isStarRing ? tree.pageActiveColor1 : tree.pageDeactiveColor1;
            }

            if (isStarRing)
            {
                if (tree.tabButton0 != null) tree.tabButton0.interactable = true;
                if (tree.tabButton1 != null) tree.tabButton1.interactable = true;
                if (tree.tabButtonText0 != null)
                {
                    tree.tabButtonText0.raycastTarget = true;
                    tree.tabButtonText0.color = tree.pageDeactiveColor;
                    tree.tabButtonText0.resizeTextMaxSize = inactiveFont;
                    tree.tabButtonText0.fontSize = inactiveFont;
                }
                if (tree.tabButtonText1 != null)
                {
                    tree.tabButtonText1.raycastTarget = true;
                    tree.tabButtonText1.color = tree.pageDeactiveColor;
                    tree.tabButtonText1.resizeTextMaxSize = inactiveFont;
                    tree.tabButtonText1.fontSize = inactiveFont;
                }
                if (tree.tabButtonBar0 != null) tree.tabButtonBar0.color = tree.pageDeactiveColor1;
                if (tree.tabButtonBar1 != null) tree.tabButtonBar1.color = tree.pageDeactiveColor1;
                SuppressOverlappingTechTreeHud(tree);
                if (tree.quitButtonRect != null) tree.quitButtonRect.anchoredPosition = new Vector2(-60f, 10f);
            }
            else
            {
                RestoreTechTreeHud(tree);
            }

            if (panelRoot != null)
            {
                panelRoot.SetActive(isStarRing);
            }
        }

        private static string FormatPowerW(long watts)
        {
            double absW = Math.Abs((double)watts);
            string sign = watts < 0 ? "-" : "";
            if (absW >= 1e9) return string.Format("{0}{1:F2} GW", sign, absW / 1e9);
            if (absW >= 1e6) return string.Format("{0}{1:F2} MW", sign, absW / 1e6);
            if (absW >= 1e3) return string.Format("{0}{1:F1} kW", sign, absW / 1e3);
            return string.Format("{0}{1:F0} W", sign, absW);
        }

        private static string FormatCompactCount(long value)
        {
            if (value >= 1000000000L) return string.Format("{0:F2}B", value / 1e9);
            if (value >= 1000000L) return string.Format("{0:F2}M", value / 1e6);
            if (value >= 10000L) return string.Format("{0:F1}k", value / 1e3);
            return value.ToString("N0");
        }

        private static string FormatRatePerMin(double perMin)
        {
            if (perMin >= 10000.0) return string.Format("{0:F1}k/分", perMin / 1000.0);
            if (perMin >= 100.0) return string.Format("{0:F0}/分", perMin);
            return string.Format("{0:F1}/分", perMin);
        }

        private static string GetVeinDisplayName(VeinTypeCoverageStat st)
        {
            if (st.productId > 0 && LDB.items != null)
            {
                ItemProto item = LDB.items.Select(st.productId);
                if (item != null && !string.IsNullOrEmpty(item.name))
                    return item.name;
            }
            switch (st.veinType)
            {
                case EVeinType.Iron: return "铁矿";
                case EVeinType.Copper: return "铜矿";
                case EVeinType.Silicium: return "硅石";
                case EVeinType.Titanium: return "钛石";
                case EVeinType.Stone: return "石矿";
                case EVeinType.Coal: return "煤矿";
                case EVeinType.Oil: return "原油";
                case EVeinType.Fireice: return "可燃冰";
                case EVeinType.Diamond: return "金伯利矿石";
                case EVeinType.Fractal: return "分形硅石";
                case EVeinType.Crysrub: return "有机晶体";
                case EVeinType.Grat: return "光栅石";
                case EVeinType.Bamboo: return "刺笋结晶";
                case EVeinType.Mag: return "单极磁石";
                default: return st.veinType.ToString();
            }
        }

        private static void RefreshPanel(bool force)
        {
            if (panelRoot == null || !panelRoot.activeSelf)
                return;

            float now = Time.unscaledTime;
            if (confirmTier > 0 && now > confirmExpireTime)
            {
                confirmTier = 0;
            }
            if (confirmClearPending && now > confirmClearExpireTime)
            {
                confirmClearPending = false;
            }
            if (actionFeedbackText != null && actionFeedbackExpireTime > 0f && now > actionFeedbackExpireTime)
            {
                actionFeedbackText.text = "";
                actionFeedbackExpireTime = -1f;
            }

            if (!force && now - lastRefreshTime < 0.25f)
                return;
            lastRefreshTime = now;

            StarRingManager.RefreshAllPlanetsIfNeeded(force);

            bool modeOn = StarRingManager.IsStarRingModeActive();
            if (modeToggleBtnText != null)
            {
                modeToggleBtnText.text = modeOn ? "星环限制模式：已启用" : "星环限制模式：未启用";
            }
            if (modeToggleBtnBg != null)
            {
                modeToggleBtnBg.color = modeOn ? new Color(0.10f, 0.50f, 0.40f, 0.96f) : new Color(0.32f, 0.28f, 0.28f, 0.96f);
            }

            List<PlanetStarRingData> allPlanets = StarRingManager.GetAllNonGasPlanetSnapshots();
            PlanetStarRingData current = null;
            if (selectedPlanetId > 0)
            {
                current = allPlanets.Find(p => p.planetId == selectedPlanetId);
            }
            if (current == null && GameMain.localPlanet != null && GameMain.localPlanet.type != EPlanetType.Gas)
            {
                current = allPlanets.Find(p => p.planetId == GameMain.localPlanet.id);
            }
            if (current == null && allPlanets.Count > 0)
            {
                current = allPlanets[0];
            }
            if (current != null)
            {
                selectedPlanetId = current.planetId;
            }

            int completedPlanets = StarRingManager.GetCompletedPlanetCount();
            if (headerStatusText != null)
            {
                string modeTip = modeOn
                    ? "限制模式生效中：仅星环覆盖经度拥有远程物流、无线输电与自动采矿能力。"
                    : "限制模式当前关闭（默认）：物流背包全图生效，可随时点击右侧按钮开启星环限制模式。";
                string pendingTip = (current != null && current.pendingBeltPrebuilds > 0)
                    ? string.Format("   ·   本星待无人机建造：{0} 格", current.pendingBeltPrebuilds)
                    : "";
                headerStatusText.text = string.Format("{0}   全星系已成环星球：{1} / {2}{3}", modeTip, completedPlanets, allPlanets.Count, pendingTip);
            }

            bool isLocalPlanet = (current != null && GameMain.localPlanet != null && GameMain.localPlanet.id == current.planetId);
            if (clearPrebuildBtn != null)
            {
                bool showClear = isLocalPlanet && current.pendingBeltPrebuilds > 0;
                clearPrebuildBtn.gameObject.SetActive(showClear);
                if (showClear)
                {
                    clearPrebuildBtnText.text = confirmClearPending
                        ? string.Format("确认清除 {0} 格虚影?", current.pendingBeltPrebuilds)
                        : string.Format("清除待建虚影 ({0})", current.pendingBeltPrebuilds);
                    clearPrebuildBtnBg.color = confirmClearPending
                        ? new Color(0.75f, 0.22f, 0.16f, 0.98f)
                        : new Color(0.45f, 0.20f, 0.18f, 0.95f);
                }
            }

            if (current == null)
            {
                if (planetNameText != null) planetNameText.text = "暂无工厂星球";
                if (ringLevelText != null) ringLevelText.text = "当前星环等级：Lv.0";
                if (ringCompletionText != null) ringCompletionText.text = "未开始构筑";
                if (radarSummaryText != null) radarSummaryText.text = "当前存档尚无已建工厂的非气态星球。在任意行星赤道 10 格高及以上架设传送带即可开始构筑星环。";
                DrawRadarTextureIfNeeded(null, null);
                for (int i = 0; i < 3; i++)
                {
                    UpdateTierCard(i, 0, i == 0 ? ColLv1 : (i == 1 ? ColLv2 : ColLv3), 0);
                }
                UpdatePowerTiles(null, modeOn);
                UpdateMineralTiles(null, modeOn);
                return;
            }

            string localTag = isLocalPlanet ? " [当前]" : "";
            if (planetNameText != null) planetNameText.text = current.planetName + localTag;

            if (ringLevelText != null)
            {
                if (current.CompletedLevel > 0)
                {
                    ringLevelText.text = string.Format("当前星环等级：Lv.{0}（已满圈）", current.CompletedLevel);
                    ringLevelText.color = current.CompletedLevel == 3 ? ColLv3 : (current.CompletedLevel == 2 ? ColLv2 : ColLv1);
                }
                else if (current.ActiveMaxTier > 0)
                {
                    ringLevelText.text = string.Format("当前星环等级：Lv.{0}（构筑中）", current.ActiveMaxTier);
                    ringLevelText.color = ColLv1;
                }
                else
                {
                    ringLevelText.text = "当前星环等级：Lv.0（未启动）";
                    ringLevelText.color = ColTextSub;
                }
            }

            if (ringCompletionText != null)
            {
                if (current.IsLv3Completed)
                {
                    ringCompletionText.text = "★ 三级星环构筑完成 ★";
                    ringCompletionText.color = ColLv3;
                }
                else if (current.IsLv2Completed)
                {
                    ringCompletionText.text = "★ 二级星环构筑完成 ★";
                    ringCompletionText.color = ColLv2;
                }
                else if (current.IsLv1Completed)
                {
                    ringCompletionText.text = "★ 星环构筑完成 (Lv.1) ★";
                    ringCompletionText.color = ColLv1;
                }
                else
                {
                    ringCompletionText.text = string.Format("未拉满一圈 ({0:F1}%)", current.Lv1Progress * 100f);
                    ringCompletionText.color = ColTextSub;
                }
            }

            UpdateTierCard(0, current.lv1Count, ColLv1, current.planetId);
            UpdateTierCard(1, current.lv2Count, ColLv2, current.planetId);
            UpdateTierCard(2, current.lv3Count, ColLv3, current.planetId);

            if (connectorArrows[0] != null)
                connectorArrows[0].color = current.lv1Count >= 360 ? ColLv1 : (current.lv1Count > 0 ? new Color(0.22f, 0.80f, 1f, 0.55f) : ColBorderIdle);
            if (connectorArrows[1] != null)
                connectorArrows[1].color = current.lv2Count >= 360 ? ColLv2 : (current.lv2Count > 0 ? new Color(1f, 0.78f, 0.22f, 0.55f) : ColBorderIdle);

            DrawRadarTextureIfNeeded(current.buckets, current.pendingPrebuildBuckets);

            if (radarSummaryText != null)
            {
                string pendingLine = current.pendingBeltPrebuilds > 0
                    ? string.Format("<color=#8CE0FF>• 待无人机填充虚影：{0} 格（建造无人机自动施工中）</color>\n", current.pendingBeltPrebuilds)
                    : "• 待无人机填充虚影：0 格（可点击右侧按钮一键放置赤道虚影）\n";
                radarSummaryText.text =
                    string.Format("• 1级远程物流覆盖：{0}° / 360° ({1:F1}%)\n", current.lv1Count, current.Lv1Progress * 100f) +
                    string.Format("• 2级无线输电覆盖：{0}° / 360° ({1:F1}%)\n", current.lv2Count, current.Lv2Progress * 100f) +
                    string.Format("• 3级自动采矿覆盖：{0}° / 360° ({1:F1}%)\n", current.lv3Count, current.Lv3Progress * 100f) +
                    pendingLine +
                    "• 提示：升级赤道传送带会自动保留低等级星环能力，按 Ctrl+L 可快速切换设置。";
            }

            UpdatePowerTiles(current, modeOn);
            UpdateMineralTiles(current, modeOn);
        }

        private static void UpdateTierCard(int index, int count, Color accent, int planetId)
        {
            TierCardUI card = tierCards[index];
            if (card == null)
                return;

            int tierNum = index + 1;
            float pct = Math.Min(1f, count / 360f);
            bool completed = count >= 360;
            bool active = count > 0;

            card.borderImage.color = completed ? accent : (active ? new Color(accent.r, accent.g, accent.b, 0.65f) : ColBorderIdle);
            card.bgImage.color = completed ? ColCardDone : (active ? ColCardActive : ColCardIdle);

            if (completed)
            {
                card.statusText.text = "状态：★ 已构筑完成 (100%)";
                card.statusText.color = accent;
            }
            else if (active)
            {
                card.statusText.text = string.Format("状态：构筑中 · 区域已生效 ({0:F1}%)", pct * 100f);
                card.statusText.color = accent;
            }
            else
            {
                card.statusText.text = "状态：未激活";
                card.statusText.color = ColTextSub;
            }

            RectTransform fillRt = card.barFill.rectTransform;
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(pct, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            card.progressText.text = string.Format("经度覆盖：{0}° / 360° ({1:F1}%)", count, pct * 100f);

            // 更新自动铺设虚影按钮状态
            if (card.paveButton != null)
            {
                if (planetId <= 0)
                {
                    card.paveButton.interactable = false;
                    card.paveBtnText.text = "暂无可用星球";
                    card.paveBtnBg.color = new Color(0.16f, 0.20f, 0.26f, 0.90f);
                    return;
                }

                StarRingAutoPaver.PavePlanSummary plan = StarRingAutoPaver.EvaluatePlan(planetId, tierNum);
                if (!plan.canExecute)
                {
                    card.paveButton.interactable = false;
                    card.paveBtnText.text = plan.blockReason;
                    bool isDone = completed;
                    card.paveBtnBg.color = isDone
                        ? new Color(0.08f, 0.34f, 0.28f, 0.92f)
                        : new Color(0.18f, 0.23f, 0.30f, 0.90f);
                    card.paveBtnText.color = isDone ? ColLv3 : ColTextSub;
                }
                else
                {
                    card.paveButton.interactable = true;
                    card.paveBtnText.color = ColTextMain;
                    bool isConfirming = (confirmTier == tierNum && confirmPlanetId == planetId && Time.unscaledTime <= confirmExpireTime);
                    int pendingOps = plan.emptySlots + plan.lowerPrebuilds;

                    if (isConfirming)
                    {
                        if (plan.emptySlots > 0 && plan.lowerBuiltBelts > 0)
                            card.paveBtnText.text = string.Format("确认放置 {0} 虚影 + 升级 {1} 格？再点执行", pendingOps, plan.lowerBuiltBelts);
                        else if (pendingOps > 0)
                            card.paveBtnText.text = string.Format("确认放置 {0} 格虚影（无人机填）？再点执行", pendingOps);
                        else
                            card.paveBtnText.text = string.Format("确认升级 {0} 格低级星环带？再点执行", plan.lowerBuiltBelts);
                        card.paveBtnBg.color = new Color(0.76f, 0.44f, 0.10f, 0.98f);
                    }
                    else
                    {
                        if (plan.emptySlots > 0)
                            card.paveBtnText.text = string.Format("自动铺设 {0}级虚影（无人机填 · {1}格）", tierNum, plan.emptySlots + plan.lowerPrebuilds);
                        else if (plan.lowerPrebuilds > 0)
                            card.paveBtnText.text = string.Format("升级待建虚影至 {0}级（{1}格）", tierNum, plan.lowerPrebuilds);
                        else
                            card.paveBtnText.text = string.Format("一键升级赤道星环至 {0}级（{1}格）", tierNum, plan.lowerBuiltBelts);

                        card.paveBtnBg.color = tierNum == 1
                            ? new Color(0.09f, 0.34f, 0.48f, 0.96f)
                            : (tierNum == 2 ? new Color(0.46f, 0.34f, 0.08f, 0.96f) : new Color(0.09f, 0.40f, 0.28f, 0.96f));
                    }
                }
            }
        }

        private static void UpdatePowerTiles(PlanetStarRingData current, bool modeOn)
        {
            if (powerTiles[0] == null)
                return;

            if (current == null)
            {
                for (int i = 0; i < 4; i++)
                {
                    powerTiles[i].valueText.text = "--";
                    powerTiles[i].valueText.color = ColTextMuted;
                    powerTiles[i].subText.text = "暂无星球数据";
                    powerTiles[i].borderImage.color = ColBorderIdle;
                }
                return;
            }

            // 1. 星球总发电 / 耗电
            long surplusW = (current.planetGenCapacityW + current.planetDischargeW) - current.planetDemandW;
            powerTiles[0].valueText.text = string.Format("{0} / {1}", FormatPowerW(current.planetGenCapacityW), FormatPowerW(current.planetDemandW));
            powerTiles[0].valueText.color = surplusW >= 0 ? ColLv3 : ColDanger;
            powerTiles[0].subText.text = surplusW >= 0
                ? string.Format("发电余量 +{0}  (实供 {1})", FormatPowerW(surplusW), FormatPowerW(current.planetServedW))
                : string.Format("电力缺口 {0}  (请增建发电设施)", FormatPowerW(surplusW));
            powerTiles[0].borderImage.color = surplusW >= 0 ? new Color(0.22f, 0.65f, 0.48f, 0.78f) : new Color(0.85f, 0.30f, 0.28f, 0.85f);

            // 2. 主电网供电率与储能
            if (current.primaryPowerNetId > 0)
            {
                float servePct = current.primaryPowerServe * 100f;
                powerTiles[1].valueText.text = string.Format("主电网 #{0} · {1:F0}%", current.primaryPowerNetId, servePct);
                powerTiles[1].valueText.color = servePct >= 99.5f ? ColLv1 : (servePct >= 70f ? ColLv2 : ColDanger);
                if (current.planetDischargeW > 0 || current.planetChargeW > 0)
                {
                    powerTiles[1].subText.text = string.Format("放电 {0} / 充电 {1}", FormatPowerW(current.planetDischargeW), FormatPowerW(current.planetChargeW));
                }
                else
                {
                    powerTiles[1].subText.text = string.Format("主网发电 {0} / 负荷 {1}", FormatPowerW(current.primaryGenCapacityW), FormatPowerW(current.primaryDemandW));
                }
                powerTiles[1].borderImage.color = servePct >= 99.5f ? new Color(0.22f, 0.66f, 0.88f, 0.78f) : new Color(0.90f, 0.65f, 0.20f, 0.85f);
            }
            else
            {
                powerTiles[1].valueText.text = "无可用电网";
                powerTiles[1].valueText.color = ColTextMuted;
                powerTiles[1].subText.text = "当前星球尚未建造发电设施";
                powerTiles[1].borderImage.color = ColBorderIdle;
            }

            // 3. 2级星环无线输电负荷
            if (!modeOn)
            {
                powerTiles[2].valueText.text = "限制模式未启用";
                powerTiles[2].valueText.color = ColTextSub;
                powerTiles[2].subText.text = string.Format("2级环覆盖 {0}° · 开启限制模式后激活无线输电", current.lv2Count);
                powerTiles[2].borderImage.color = ColBorderIdle;
            }
            else if (current.lv2Count <= 0)
            {
                powerTiles[2].valueText.text = "未铺设 2 级星环";
                powerTiles[2].valueText.color = ColTextMuted;
                powerTiles[2].subText.text = "铺设 2 级及以上赤道星环即可免电线杆供电";
                powerTiles[2].borderImage.color = ColBorderIdle;
            }
            else
            {
                powerTiles[2].valueText.text = string.Format("接管 {0} 台 · {1}", current.poweredConsumerCount, FormatPowerW(current.wirelessPowerDemandW));
                powerTiles[2].valueText.color = ColLv2;
                powerTiles[2].subText.text = string.Format("2级星环无线输电覆盖 {0}° ({1:F1}%)", current.lv2Count, current.Lv2Progress * 100f);
                powerTiles[2].borderImage.color = new Color(0.92f, 0.72f, 0.20f, 0.85f);
            }

            // 4. 全星用电设施状态
            powerTiles[3].valueText.text = string.Format("用电设施 {0} 台", current.totalConsumerCount);
            powerTiles[3].valueText.color = ColTextMain;
            if (current.unconnectedConsumerCount > 0)
            {
                powerTiles[3].subText.text = string.Format("未供电离网 {0} 台  ·  星环已无线接管 {1} 台", current.unconnectedConsumerCount, current.poweredConsumerCount);
                powerTiles[3].borderImage.color = new Color(0.88f, 0.54f, 0.24f, 0.80f);
            }
            else if (current.poweredConsumerCount > 0)
            {
                powerTiles[3].subText.text = string.Format("全星正常供电（含星环无线接管 {0} 台）", current.poweredConsumerCount);
                powerTiles[3].borderImage.color = new Color(0.28f, 0.82f, 0.56f, 0.80f);
            }
            else
            {
                powerTiles[3].subText.text = "全星用电设施均已并入电力网络";
                powerTiles[3].borderImage.color = ColBorderIdle;
            }
        }

        private static void UpdateMineralTiles(PlanetStarRingData current, bool modeOn)
        {
            double speedScale = (GameMain.history != null && GameMain.history.miningSpeedScale > 0.0)
                ? GameMain.history.miningSpeedScale
                : 1.0;

            bool hasOcean = current != null && current.waterItemId > 0;
            if (current == null || (current.veinStats.Count == 0 && !hasOcean))
            {
                if (mineralSummaryText != null)
                {
                    mineralSummaryText.text = "已覆盖矿脉：0 / 0   ·   矿种：0 / 0   ·   预计总采矿：0/分";
                }
                if (mineralEmptyText != null)
                {
                    mineralEmptyText.gameObject.SetActive(true);
                    mineralEmptyText.text = current == null ? "暂无星球矿物数据" : "当前星球暂无活跃矿脉与海洋资源。";
                }
                for (int i = 0; i < MineralTileCount; i++)
                {
                    if (mineralTiles[i] != null) mineralTiles[i].root.SetActive(false);
                }
                return;
            }

            float veinPct = current.totalVeinCount > 0 ? (current.coveredVeinCount * 100f / current.totalVeinCount) : 0f;
            if (mineralSummaryText != null)
            {
                string oceanTag = "";
                if (hasOcean)
                {
                    ItemProto wp = LDB.items != null ? LDB.items.Select(current.waterItemId) : null;
                    string wName = (wp != null && !string.IsNullOrEmpty(wp.name)) ? wp.name : (current.waterItemId == 1116 ? "硫酸" : "水");
                    oceanTag = current.lv3Count > 0
                        ? string.Format("   ·   海洋：{0}(满速补满)", wName)
                        : string.Format("   ·   海洋：{0}(待3级环)", wName);
                }
                string activeTag = (!modeOn && (current.coveredVeinCount > 0 || (hasOcean && current.lv3Count > 0))) ? " [需启限制模式]" : "";
                mineralSummaryText.text = string.Format(
                    "已覆盖矿脉：{0} / {1} ({2:F1}%)   ·   矿种：{3} / {4}   ·   采矿：{5} (x{6:F2}){7}{8}",
                    current.coveredVeinCount,
                    current.totalVeinCount,
                    veinPct,
                    current.coveredVeinTypeCount,
                    current.totalVeinTypeCount,
                    FormatRatePerMin(current.totalCoveredRatePerMin),
                    speedScale,
                    oceanTag,
                    activeTag);
            }

            if (mineralEmptyText != null)
            {
                mineralEmptyText.gameObject.SetActive(false);
            }

            int tileIdx = 0;

            // 若星球存在可开采海洋（水 / 硫酸等），优先展示为第一格「无限海洋」资源卡
            if (hasOcean && tileIdx < MineralTileCount)
            {
                MineralTileUI oceanTile = mineralTiles[tileIdx++];
                if (oceanTile != null)
                {
                    oceanTile.root.SetActive(true);
                    ItemProto wp = LDB.items != null ? LDB.items.Select(current.waterItemId) : null;
                    if (wp != null && wp.iconSprite != null)
                    {
                        oceanTile.iconImage.sprite = wp.iconSprite;
                        oceanTile.iconImage.color = Color.white;
                    }
                    else
                    {
                        oceanTile.iconImage.sprite = null;
                        oceanTile.iconImage.color = ColLv1;
                    }

                    bool oceanActive = current.lv3Count > 0;
                    string wName = (wp != null && !string.IsNullOrEmpty(wp.name)) ? wp.name : (current.waterItemId == 1116 ? "硫酸" : "水");
                    oceanTile.nameText.text = wName + "海洋";
                    oceanTile.nameText.color = oceanActive ? ColTextMain : ColTextSub;

                    oceanTile.countText.text = oceanActive ? "∞ 满速" : "∞ 无限";
                    oceanTile.countText.color = oceanActive ? ColLv3 : ColTextMuted;

                    oceanTile.borderImage.color = oceanActive
                        ? new Color(0.28f, 0.90f, 0.72f, 0.90f)
                        : new Color(0.20f, 0.28f, 0.38f, 0.75f);
                    oceanTile.bgImage.color = oceanActive
                        ? new Color(0.06f, 0.16f, 0.22f, 0.96f)
                        : new Color(0.05f, 0.09f, 0.14f, 0.94f);

                    if (oceanActive)
                        oceanTile.detailText.text = modeOn ? "3级环满速开采 · 自动补满堆叠" : "已覆盖 · 开启限制模式后补满堆叠";
                    else
                        oceanTile.detailText.text = "无限海洋资源 · 铺设3级环即可补满";
                }
            }

            int veinIdx = 0;
            for (; tileIdx < MineralTileCount; tileIdx++)
            {
                MineralTileUI tile = mineralTiles[tileIdx];
                if (tile == null) continue;

                if (veinIdx >= current.veinStats.Count)
                {
                    tile.root.SetActive(false);
                    continue;
                }

                VeinTypeCoverageStat st = current.veinStats[veinIdx++];
                tile.root.SetActive(true);

                ItemProto proto = (st.productId > 0 && LDB.items != null) ? LDB.items.Select(st.productId) : null;
                if (proto != null && proto.iconSprite != null)
                {
                    tile.iconImage.sprite = proto.iconSprite;
                    tile.iconImage.color = Color.white;
                }
                else
                {
                    tile.iconImage.sprite = null;
                    tile.iconImage.color = ColTextSub;
                }

                bool hasCovered = st.coveredNodes > 0;
                bool fullCovered = st.coveredNodes >= st.totalNodes && st.totalNodes > 0;
                tile.nameText.text = GetVeinDisplayName(st);
                tile.nameText.color = hasCovered ? ColTextMain : ColTextSub;

                tile.countText.text = string.Format("{0}/{1} 脉", st.coveredNodes, st.totalNodes);
                tile.countText.color = fullCovered ? ColLv3 : (hasCovered ? ColLv1 : ColTextMuted);

                tile.borderImage.color = fullCovered
                    ? new Color(0.28f, 0.88f, 0.58f, 0.88f)
                    : (hasCovered ? new Color(0.22f, 0.72f, 0.92f, 0.78f) : new Color(0.20f, 0.28f, 0.38f, 0.75f));
                tile.bgImage.color = hasCovered
                    ? new Color(0.06f, 0.14f, 0.20f, 0.96f)
                    : new Color(0.05f, 0.09f, 0.14f, 0.94f);

                if (st.veinType == EVeinType.Oil)
                {
                    double totalOilPerSec = st.totalAmount * (double)VeinData.oilSpeedMultiplier * speedScale;
                    if (hasCovered)
                        tile.detailText.text = string.Format("覆盖 {0:F1}/s · +{1}", st.coveredRatePerSec, FormatRatePerMin(st.coveredRatePerSec * 60.0));
                    else
                        tile.detailText.text = string.Format("总产 {0:F1}/s · 待3级环覆盖", totalOilPerSec);
                }
                else
                {
                    if (hasCovered)
                        tile.detailText.text = string.Format("覆盖 {0} · +{1}", FormatCompactCount(st.coveredAmount), FormatRatePerMin(st.coveredRatePerSec * 60.0));
                    else
                        tile.detailText.text = string.Format("总储 {0} · 待3级环覆盖", FormatCompactCount(st.totalAmount));
                }
            }
        }

        private static int ComputeRadarSignature(byte[] buckets, byte[] pendingBuckets)
        {
            unchecked
            {
                int hash = 17;
                if (buckets != null)
                {
                    for (int i = 0; i < 360; i++)
                        hash = hash * 31 + buckets[i];
                }
                hash = hash * 31 + 997;
                if (pendingBuckets != null)
                {
                    for (int i = 0; i < 360; i++)
                        hash = hash * 31 + pendingBuckets[i];
                }
                return hash;
            }
        }

        private static void DrawRadarTextureIfNeeded(byte[] buckets, byte[] pendingBuckets)
        {
            if (ringRadarTex == null)
                return;

            int sig = ComputeRadarSignature(buckets, pendingBuckets);
            if (sig == lastRadarSignature)
                return;
            lastRadarSignature = sig;

            int size = ringRadarTex.width;
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float outerRimR = size * 0.485f;
            float outerR = size * 0.455f;
            float innerR = size * 0.305f;
            float glowR = size * 0.275f;
            float coreR = size * 0.250f;

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color planetCore = new Color(0.07f, 0.15f, 0.25f, 0.95f);
            Color planetRim = new Color(0.18f, 0.54f, 0.78f, 0.65f);
            Color gridLine = new Color(0.24f, 0.42f, 0.58f, 0.52f);
            Color tickCol = new Color(0.42f, 0.62f, 0.78f, 0.75f);

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = y - cy;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    int idx = y * size + x;

                    if (dist >= outerR && dist <= outerRimR)
                    {
                        float deg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                        if (deg < 0f) deg += 360f;
                        int b = ((int)Math.Floor(deg)) % 360;
                        byte builtTier = (buckets != null) ? buckets[b] : (byte)0;
                        byte pendTier = (pendingBuckets != null) ? pendingBuckets[b] : (byte)0;

                        if (pendTier > builtTier)
                        {
                            // 外缘待无人机填充虚影弧
                            pixels[idx] = ColPending;
                        }
                        else if (b % 30 == 0 || b % 30 == 29)
                        {
                            pixels[idx] = tickCol;
                        }
                        else
                        {
                            pixels[idx] = clear;
                        }
                    }
                    else if (dist >= innerR && dist < outerR)
                    {
                        float deg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                        if (deg < 0f) deg += 360f;
                        int b = ((int)Math.Floor(deg)) % 360;
                        byte tier = (buckets != null) ? buckets[b] : (byte)0;
                        byte pendTier = (pendingBuckets != null) ? pendingBuckets[b] : (byte)0;

                        if (tier >= 3) pixels[idx] = ColLv3;
                        else if (tier == 2) pixels[idx] = ColLv2;
                        else if (tier == 1) pixels[idx] = ColLv1;
                        else if (pendTier > 0) pixels[idx] = new Color(0.24f, 0.46f, 0.66f, 0.88f);
                        else pixels[idx] = ColUncovered;
                    }
                    else if (dist >= coreR && dist <= glowR)
                    {
                        pixels[idx] = planetRim;
                    }
                    else if (dist < coreR)
                    {
                        if (Mathf.Abs(dx) < 1.1f || Mathf.Abs(dy) < 1.1f)
                            pixels[idx] = gridLine;
                        else
                            pixels[idx] = planetCore;
                    }
                    else
                    {
                        pixels[idx] = clear;
                    }
                }
            }

            ringRadarTex.SetPixels(pixels);
            ringRadarTex.Apply();
        }

        // --- Harmony Patches on UITechTree ---

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UITechTree), "_OnOpen")]
        private static void UITechTree_OnOpen_Postfix(UITechTree __instance)
        {
            EnsureInitialized(__instance);
            ResetConfirmStates();
            if (GameMain.localPlanet != null && GameMain.localPlanet.type != EPlanetType.Gas)
            {
                selectedPlanetId = GameMain.localPlanet.id;
            }
            UpdateTabVisuals(__instance);
            RefreshPanel(true);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UITechTree), "OnPageChanged")]
        private static void UITechTree_OnPageChanged_Postfix(UITechTree __instance)
        {
            EnsureInitialized(__instance);
            ResetConfirmStates();
            UpdateTabVisuals(__instance);
            if (__instance.page == StarRingPage)
            {
                RefreshPanel(true);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UITechTree), "_OnUpdate")]
        private static void UITechTree_OnUpdate_Postfix(UITechTree __instance)
        {
            if (__instance != null && __instance.page == StarRingPage)
            {
                SuppressOverlappingTechTreeHud(__instance);
                RefreshPanel(false);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UITechTree), "_OnClose")]
        private static void UITechTree_OnClose_Postfix()
        {
            ResetConfirmStates();
            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UITechTree), "UpdateDrag")]
        private static bool UITechTree_UpdateDrag_Prefix(UITechTree __instance)
        {
            return __instance == null || __instance.page != StarRingPage;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UITechTree), "UpdateMove")]
        private static bool UITechTree_UpdateMove_Prefix(UITechTree __instance)
        {
            return __instance == null || __instance.page != StarRingPage;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UITechTree), "UpdateScale")]
        private static bool UITechTree_UpdateScale_Prefix(UITechTree __instance)
        {
            return __instance == null || __instance.page != StarRingPage;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UITechTree), "UpdateCenterView")]
        private static bool UITechTree_UpdateCenterView_Prefix(UITechTree __instance)
        {
            return __instance == null || __instance.page != StarRingPage;
        }
    }
}

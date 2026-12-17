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
        }

        private static UITechTree boundTree;
        private static Button tabButton2;
        private static Text tabButtonText2;
        private static Image tabButtonBar2;

        private static GameObject panelRoot;
        private static Font uiFont;

        private static Text headerStatusText;
        private static Text modeToggleBtnText;
        private static Image modeToggleBtnBg;
        private static Text planetNameText;
        private static Text ringLevelText;
        private static Text ringCompletionText;

        private static readonly TierCardUI[] tierCards = new TierCardUI[3];
        private static readonly Image[] connectorArrows = new Image[2];

        private static RawImage ringRadarImage;
        private static Texture2D ringRadarTex;
        private static Text detailStatsText;

        private static int selectedPlanetId = 0;
        private static float lastRefreshTime = -10f;

        private static readonly Color ColBgDark = new Color(0.05f, 0.09f, 0.14f, 0.96f);
        private static readonly Color ColCardIdle = new Color(0.08f, 0.13f, 0.20f, 0.95f);
        private static readonly Color ColCardActive = new Color(0.07f, 0.17f, 0.26f, 0.96f);
        private static readonly Color ColCardDone = new Color(0.06f, 0.21f, 0.22f, 0.96f);
        private static readonly Color ColBorderIdle = new Color(0.28f, 0.36f, 0.45f, 0.85f);
        private static readonly Color ColLv1 = new Color(0.22f, 0.78f, 1.00f, 1f);
        private static readonly Color ColLv2 = new Color(1.00f, 0.78f, 0.20f, 1f);
        private static readonly Color ColLv3 = new Color(0.35f, 0.98f, 0.65f, 1f);
        private static readonly Color ColUncovered = new Color(0.16f, 0.21f, 0.28f, 0.9f);
        private static readonly Color ColTextMain = new Color(0.92f, 0.97f, 1.00f, 1f);
        private static readonly Color ColTextSub = new Color(0.68f, 0.80f, 0.90f, 1f);

        private static void EnsureInitialized(UITechTree tree)
        {
            if (tree == null || tree.tabButton0 == null || tree.tabButton1 == null || tree.graphGroup0 == null)
                return;

            if (ReferenceEquals(boundTree, tree) && tabButton2 != null && panelRoot != null)
                return;

            CleanupUI();
            boundTree = tree;
            uiFont = tree.tabButtonText0 != null ? tree.tabButtonText0.font : Resources.GetBuiltinResource<Font>("Arial.ttf");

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
            boundTree = null;
        }

        private static void CreateStarRingTab(UITechTree tree)
        {
            GameObject clone = UnityEngine.Object.Instantiate(tree.tabButton1.gameObject, tree.tabButton1.transform.parent);
            clone.name = "tab-button-starring";
            tabButton2 = clone.GetComponent<Button>();

            // 彻底替换 onClick，清除从 tabButton1 克隆出来的持久化 OnTab1ButtonClick 监听器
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
            if (rt0 != null && rt1 != null && rt2 != null)
            {
                Vector2 delta = rt1.anchoredPosition - rt0.anchoredPosition;
                if (delta.sqrMagnitude < 10f)
                {
                    delta = new Vector2(160f, 0f);
                }
                rt2.anchoredPosition = rt1.anchoredPosition + delta;
            }

            // 移除从 tabButton1 克隆出来的 Localizer 组件，防止其将按钮文本重置回“升级”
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

        private static Image CreateImage(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private static Text CreateText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, string content, int fontSize, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Text txt = rt.gameObject.AddComponent<Text>();
            txt.font = uiFont;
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

        private static Button CreateActionButton(string name, Transform parent, Vector2 pos, Vector2 size, string label, int fontSize, Color bgColor, Action onClick, out Text labelText, out Image bgImg)
        {
            bgImg = CreateImage(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size, bgColor);
            Button btn = bgImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            btn.colors = cb;
            btn.onClick.AddListener(() =>
            {
                if (onClick != null) onClick();
            });

            labelText = CreateText("Label", bgImg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, label, fontSize, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold);
            return btn;
        }

        private static void CreateStarRingPanel(UITechTree tree)
        {
            Transform parent = tree.graphGroup0.parent;
            panelRoot = new GameObject("star-ring-tech-panel");
            panelRoot.transform.SetParent(parent, false);
            // 将面板放在 graphGroup0/graphGroup1 紧后方，确保位于顶部页签栏、暂停栏、元数据与返回按钮之下，不遮挡也不断触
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
            rootBg.color = new Color(0.04f, 0.08f, 0.13f, 0.68f);
            rootBg.raycastTarget = false;

            // 中央内容容器（1160 x 720，居中显示，适配各分辨率）
            RectTransform container = CreateRect("Content", panelRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1160f, 700f));

            // 顶部总览栏
            Image topBar = CreateImage("TopBar", container, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(1140f, 118f), new Color(0.07f, 0.13f, 0.21f, 0.95f));
            CreateImage("TopBarAccent", topBar.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), ColLv1);

            CreateText("Title", topBar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -12f), new Vector2(460f, 36f), "星环工程 · STAR RING TECH TREE", 24, TextAnchor.MiddleLeft, ColLv1, FontStyle.Bold);
            headerStatusText = CreateText("HeaderStatus", topBar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -52f), new Vector2(720f, 26f), "", 15, TextAnchor.MiddleLeft, ColTextSub);

            // 模式开关按钮
            CreateActionButton("ModeToggleBtn", topBar.transform, new Vector2(435f, 24f), new Vector2(230f, 36f), "星环限制模式：关闭", 15, new Color(0.25f, 0.30f, 0.38f, 0.95f), ToggleStarRingMode, out modeToggleBtnText, out modeToggleBtnBg);

            // 星球切换行
            Text dummyTxt;
            Image dummyBg;
            CreateActionButton("PrevPlanetBtn", topBar.transform, new Vector2(-460f, -32f), new Vector2(110f, 30f), "< 上一颗星球", 14, new Color(0.14f, 0.25f, 0.38f, 0.95f), () => CyclePlanet(-1), out dummyTxt, out dummyBg);
            planetNameText = CreateText("PlanetName", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-280f, -32f), new Vector2(230f, 30f), "当前星球", 17, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold);
            CreateActionButton("NextPlanetBtn", topBar.transform, new Vector2(-100f, -32f), new Vector2(110f, 30f), "下一颗星球 >", 14, new Color(0.14f, 0.25f, 0.38f, 0.95f), () => CyclePlanet(1), out dummyTxt, out dummyBg);
            CreateActionButton("LocalPlanetBtn", topBar.transform, new Vector2(18f, -32f), new Vector2(105f, 30f), "当前所在星球", 13, new Color(0.12f, 0.32f, 0.42f, 0.95f), SelectLocalPlanet, out dummyTxt, out dummyBg);

            ringLevelText = CreateText("RingLevel", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(215f, -32f), new Vector2(250f, 30f), "当前等级：Lv.0", 17, TextAnchor.MiddleCenter, ColLv2, FontStyle.Bold);
            ringCompletionText = CreateText("RingCompletion", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(445f, -32f), new Vector2(215f, 30f), "星环构筑中", 16, TextAnchor.MiddleCenter, ColTextSub, FontStyle.Bold);

            // 中部：三级星环科技节点卡片 + 连接箭头
            float cardY = 66f;
            float[] cardX = new float[] { -380f, 0f, 380f };
            string[] titles = new string[]
            {
                "星环 I · 物质传输环",
                "星环 II · 轨道输电环",
                "星环 III · 行星采矿环"
            };
            string[] reqs = new string[]
            {
                "条件：赤道 10 格高及以上 · 1级(及以上)传送带",
                "条件：赤道 10 格高及以上 · 2级(及以上)传送带",
                "条件：赤道 10 格高及以上 · 3级传送带"
            };
            string[] descs = new string[]
            {
                "解锁所覆盖经度范围内（全纬度）的物流背包远程收发物品能力。\n拉满 360° 一圈即完成一级星环构筑。",
                "在远程收发基础上，为覆盖经度内的用电设施提供无线输电，免去电线杆，电量由当前星球主电网承担。",
                "在远程收发与无线输电基础上，自动开采覆盖经度内的全部矿脉（遵循采矿科技速度与消耗），矿物直入物流背包。"
            };
            int[] beltProtoIds = new int[] { 2001, 2002, 2003 };
            Color[] tierColors = new Color[] { ColLv1, ColLv2, ColLv3 };

            for (int i = 0; i < 3; i++)
            {
                TierCardUI card = new TierCardUI();
                card.borderImage = CreateImage("TierCardBorder_" + i, container, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(cardX[i], cardY), new Vector2(336f, 276f), ColBorderIdle);
                card.bgImage = CreateImage("TierCardBg_" + i, card.borderImage.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, -4f), ColCardIdle);

                Image iconBg = CreateImage("IconBg", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -14f), new Vector2(56f, 56f), new Color(0.04f, 0.08f, 0.13f, 0.95f));
                card.iconImage = CreateImage("Icon", iconBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, -6f), Color.white);
                ItemProto beltProto = LDB.items != null ? LDB.items.Select(beltProtoIds[i]) : null;
                if (beltProto != null && beltProto.iconSprite != null)
                {
                    card.iconImage.sprite = beltProto.iconSprite;
                }
                else
                {
                    card.iconImage.color = tierColors[i];
                }

                card.titleText = CreateText("Title", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(80f, -14f), new Vector2(-94f, 30f), titles[i], 18, TextAnchor.MiddleLeft, tierColors[i], FontStyle.Bold);
                card.statusText = CreateText("Status", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(80f, -46f), new Vector2(-94f, 24f), "状态：未激活", 14, TextAnchor.MiddleLeft, ColTextSub, FontStyle.Bold);

                card.reqText = CreateText("Req", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(14f, -80f), new Vector2(-28f, 26f), reqs[i], 13, TextAnchor.MiddleLeft, new Color(0.85f, 0.90f, 0.96f, 1f));
                card.descText = CreateText("Desc", card.bgImage.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(14f, -112f), new Vector2(-28f, 88f), descs[i], 14, TextAnchor.UpperLeft, ColTextSub);

                Image barBg = CreateImage("BarBg", card.bgImage.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(-28f, 18f), new Color(0.04f, 0.07f, 0.11f, 1f));
                card.barFill = CreateImage("BarFill", barBg.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, tierColors[i]);
                card.progressText = CreateText("Progress", card.bgImage.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(-28f, 24f), "覆盖进度：0° / 360° (0.0%)", 14, TextAnchor.MiddleCenter, ColTextMain, FontStyle.Bold);

                tierCards[i] = card;
            }

            // 节点间连接箭头
            float[] arrowX = new float[] { -190f, 190f };
            for (int i = 0; i < 2; i++)
            {
                Image arrow = CreateImage("Connector_" + i, container, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(arrowX[i], cardY), new Vector2(36f, 6f), ColBorderIdle);
                CreateText("ArrowHead", arrow.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(4f, 1f), new Vector2(24f, 28f), "▶", 18, TextAnchor.MiddleCenter, ColTextSub, FontStyle.Bold);
                connectorArrows[i] = arrow;
            }

            // 底部：360° 赤道星环雷达图 + 详细运行状态
            Image bottomBox = CreateImage("BottomBox", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(1140f, 250f), new Color(0.06f, 0.11f, 0.18f, 0.95f));

            ringRadarTex = new Texture2D(220, 220, TextureFormat.ARGB32, false);
            ringRadarTex.filterMode = FilterMode.Bilinear;
            RectTransform radarRt = CreateRect("RingRadar", bottomBox.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(210f, 210f));
            ringRadarImage = radarRt.gameObject.AddComponent<RawImage>();
            ringRadarImage.texture = ringRadarTex;

            CreateText("RadarTitle", bottomBox.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(266f, -16f), new Vector2(420f, 28f), "赤道 360° 经度星环覆盖实况", 18, TextAnchor.MiddleLeft, ColLv1, FontStyle.Bold);
            CreateText("RadarLegend", bottomBox.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(266f, -46f), new Vector2(840f, 24f), "图例：■ 深灰 = 未覆盖    ■ 蓝青 = 1级(远程物流)    ■ 金黄 = 2级(+无线输电)    ■ 翠绿 = 3级(+自动采矿)", 14, TextAnchor.MiddleLeft, ColTextSub);

            detailStatsText = CreateText("DetailStats", bottomBox.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(266f, -80f), new Vector2(-290f, 158f), "", 15, TextAnchor.UpperLeft, ColTextMain);

            panelRoot.SetActive(false);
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
            RefreshPanel(true);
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
                if (tree.graphGroup0 != null) tree.graphGroup0.gameObject.SetActive(false);
                if (tree.graphGroup1 != null) tree.graphGroup1.gameObject.SetActive(false);
                if (tree.dataValueGroup != null) tree.dataValueGroup.gameObject.SetActive(false);
                if (tree.propertyGroup != null) tree.propertyGroup.gameObject.SetActive(false);
                if (tree.quitButtonRect != null) tree.quitButtonRect.anchoredPosition = new Vector2(-60f, 10f);
                if (tree.showPropertyRect != null) tree.showPropertyRect.anchoredPosition = new Vector2(0f, 0f);
            }

            if (panelRoot != null)
            {
                panelRoot.SetActive(isStarRing);
            }
        }

        private static void RefreshPanel(bool force)
        {
            if (panelRoot == null || !panelRoot.activeSelf)
                return;

            float now = Time.unscaledTime;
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
                modeToggleBtnBg.color = modeOn ? new Color(0.10f, 0.48f, 0.40f, 0.96f) : new Color(0.32f, 0.28f, 0.28f, 0.95f);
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
                    ? "限制模式生效中：仅星环覆盖经度拥有对应能力。"
                    : "限制模式当前关闭（默认）：物流背包保持全图生效，可随时点击右侧按钮开启星环限制模式。";
                headerStatusText.text = string.Format("{0}   全星系已完成星环星球：{1} / {2}", modeTip, completedPlanets, allPlanets.Count);
            }

            if (current == null)
            {
                if (planetNameText != null) planetNameText.text = "暂无工厂星球";
                if (ringLevelText != null) ringLevelText.text = "当前等级：Lv.0";
                if (ringCompletionText != null) ringCompletionText.text = "未开始构筑";
                if (detailStatsText != null) detailStatsText.text = "当前存档尚无已建工厂的非气态星球。在任意行星赤道 10 格高及以上架设传送带即可开始构筑星环。";
                DrawRadarTexture(null);
                for (int i = 0; i < 3; i++)
                {
                    UpdateTierCard(i, 0, i == 0 ? ColLv1 : (i == 1 ? ColLv2 : ColLv3));
                }
                return;
            }

            string localTag = (GameMain.localPlanet != null && GameMain.localPlanet.id == current.planetId) ? " [当前]" : "";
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

            UpdateTierCard(0, current.lv1Count, ColLv1);
            UpdateTierCard(1, current.lv2Count, ColLv2);
            UpdateTierCard(2, current.lv3Count, ColLv3);

            if (connectorArrows[0] != null)
                connectorArrows[0].color = current.lv1Count >= 360 ? ColLv1 : (current.lv1Count > 0 ? new Color(0.22f, 0.78f, 1f, 0.45f) : ColBorderIdle);
            if (connectorArrows[1] != null)
                connectorArrows[1].color = current.lv2Count >= 360 ? ColLv2 : (current.lv2Count > 0 ? new Color(1f, 0.78f, 0.2f, 0.45f) : ColBorderIdle);

            DrawRadarTexture(current.buckets);

            if (detailStatsText != null)
            {
                string powerInfo;
                if (!modeOn)
                {
                    powerInfo = "未启用星环限制模式（无线输电与星环采矿待开启限制模式后生效）";
                }
                else if (current.lv2Count == 0)
                {
                    powerInfo = "尚未铺设 2 级及以上赤道星环传送带";
                }
                else if (current.primaryPowerNetId <= 0)
                {
                    powerInfo = "当前星球暂无可用发电电网（请在星球上建造发电设施）";
                }
                else
                {
                    powerInfo = string.Format("主电网 #{0}（供电率 {1:F0}%），已无线接管 {2} 台用电建筑",
                        current.primaryPowerNetId, current.primaryPowerServe * 100f, current.poweredConsumerCount);
                }

                string miningInfo = current.lv3Count > 0
                    ? string.Format("已覆盖 {0} 个活跃矿脉节点（按采矿科技速度与消耗直入物流背包）", current.coveredVeinCount)
                    : "尚未铺设 3 级赤道星环传送带";

                detailStatsText.text =
                    string.Format("• 建造规范：在赤道纬度 ±{0:F0}° 范围内，按 ↑ 将传送带抬升至 ≥10 格高；覆盖满 360° 即算星环构筑完成。\n", StarRingManager.EquatorMaxLatDeg) +
                    string.Format("• 1级远程物流覆盖：{0}° / 360° ({1:F1}%)\n", current.lv1Count, current.Lv1Progress * 100f) +
                    string.Format("• 2级星环无线输电：{0}\n", powerInfo) +
                    string.Format("• 3级星环自动采矿：{0}\n", miningInfo) +
                    "• 提示：升级赤道传送带会自动保留所有低等级星环能力，也可按 Ctrl+L 打开模组面板快速切换。";
            }
        }

        private static void UpdateTierCard(int index, int count, Color accent)
        {
            TierCardUI card = tierCards[index];
            if (card == null)
                return;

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
        }

        private static void DrawRadarTexture(byte[] buckets)
        {
            if (ringRadarTex == null)
                return;

            int size = ringRadarTex.width;
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float outerR = size * 0.46f;
            float innerR = size * 0.30f;
            float coreR = size * 0.24f;
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color planetCore = new Color(0.08f, 0.16f, 0.25f, 0.92f);
            Color gridLine = new Color(0.25f, 0.40f, 0.55f, 0.55f);

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = y - cy;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    int idx = y * size + x;

                    if (dist >= innerR && dist <= outerR)
                    {
                        float deg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                        if (deg < 0f) deg += 360f;
                        int b = ((int)Math.Floor(deg)) % 360;
                        byte tier = (buckets != null) ? buckets[b] : (byte)0;

                        if (tier >= 3) pixels[idx] = ColLv3;
                        else if (tier == 2) pixels[idx] = ColLv2;
                        else if (tier == 1) pixels[idx] = ColLv1;
                        else pixels[idx] = ColUncovered;
                    }
                    else if (dist < coreR)
                    {
                        if (Mathf.Abs(dx) < 1f || Mathf.Abs(dy) < 1f)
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
                RefreshPanel(false);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UITechTree), "_OnClose")]
        private static void UITechTree_OnClose_Postfix()
        {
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

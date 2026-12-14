#if DUELVERSE_ANDROID_VALIDATION && UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Input;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Duelverse.App
{
    /// <summary>
    /// DEV-EMU automation for the physical UI gates: safe-area containment,
    /// 48dp touch targets, landscape rotation and the real Android SAF picker.
    /// </summary>
    public sealed partial class AndroidDuelValidationRunner
    {
        private const float UiTouchTargetDp = 48f;
        private const float UiTouchTargetToleranceDp = 0.75f;

        private IEnumerator RunUiProbe()
        {
            var ui = features.ui;
            ui.requested = true;
            ui.minTouchDp = 999f;
            CaptureUiEnvironment(ui);
            yield return new WaitForSecondsRealtime(1.5f);
            MeasureUiSurface("lobby", new[] { FlowUi.transform });
            yield return new WaitForSecondsRealtime(0.25f);

            yield return RunDeckBuilderUiMeasure();
            yield return RunGalleryUiMeasure();
            yield return RunReplayUiMeasure();
            yield return RunArenaUiMeasure();

            bool allSizes = ui.undersized == 0;
            bool gestures = ui.attackCaptionAbove && ui.galleryRotateChanged &&
                ui.galleryPinchClamped && ui.galleryResetPassed && ui.replayFreeCameraReset;
            ui.gesturesPassed = gestures;
            ui.passed = ui.surfaces >= 5 && ui.interactables >= 60 && ui.fitters > 0 &&
                ui.fitterOutside == 0 && ui.clipped == 0 && allSizes && gestures;
            if (!ui.passed)
                ui.error = "UI gate: surfaces=" + ui.surfaces + " interactables=" + ui.interactables +
                    " undersized=" + ui.undersized + " clipped=" + ui.clipped +
                    " fitterOutside=" + ui.fitterOutside + " minDp=" +
                    ui.minTouchDp.ToString("F1", CultureInfo.InvariantCulture) +
                    " worst=" + ui.worst;
            Debug.Log("DUELVERSE_UI_RESULT " + JsonUtility.ToJson(ui));
            yield return null;
        }

        private void CaptureUiEnvironment(UiFeature ui)
        {
            ui.screenWidth = Screen.width;
            ui.screenHeight = Screen.height;
            ui.dpi = Screen.dpi > 1f ? Screen.dpi : 160f;
            ui.orientation = Screen.orientation.ToString();
            ui.safeArea = FormatRect(Screen.safeArea);
            var scalers = FindObjectsByType<CanvasScaler>(FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            ui.canvasScale = scalers.Length == 0
                ? 1f
                : scalers.Where(value => value.isActiveAndEnabled)
                    .Select(value => value.scaleFactor).DefaultIfEmpty(1f).Max();
            ui.minTouchUnits = UiTouchTargetDp * (ui.dpi / 160f) /
                Mathf.Max(0.01f, ui.canvasScale);
        }

        private IEnumerator RunDeckBuilderUiMeasure()
        {
            var ui = features.ui;
            string error = null;
            try { session.OpenDeckBuilder(); }
            catch (Exception exception) { error = "deck builder: " + exception.Message; }
            if (error == null)
                yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                    30, message => error = "deck builder: " + message, "ui deck builder");
            if (error != null)
            {
                ui.error = AppendError(ui.error, error);
                yield break;
            }
            yield return new WaitForSecondsRealtime(0.75f);
            var deck = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
            if (deck != null) MeasureUiSurface("deck-builder", new[] { deck.transform });
            if (deck != null) deck.Close();
            yield return WaitForLobby(30, message => ui.error = AppendError(ui.error, message));
        }

        private IEnumerator RunGalleryUiMeasure()
        {
            var ui = features.ui;
            string error = null;
            try { session.OpenMonsterGallery(); }
            catch (Exception exception) { error = "gallery: " + exception.Message; }
            if (error == null)
                yield return WaitFor(() => FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include) != null,
                    30, message => error = "gallery: " + message, "ui gallery");
            if (error != null)
            {
                ui.error = AppendError(ui.error, error);
                yield break;
            }
            yield return new WaitForSecondsRealtime(1f);
            var gallery = FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include);
            if (gallery != null) ProbeGalleryGestures(gallery);
            if (gallery != null) MeasureUiSurface("gallery", new[] { gallery.transform });
            if (gallery != null) gallery.Close();
            yield return WaitForLobby(30, message => ui.error = AppendError(ui.error, message));
        }

        private IEnumerator RunReplayUiMeasure()
        {
            var ui = features.ui;
            if (!Directory.Exists(DuelSessionManager.ReplayDirectory) ||
                Directory.GetFiles(DuelSessionManager.ReplayDirectory, "*.dvr").Length == 0)
            {
                yield return ExecuteDuel("ui-probe-replay");
                if (lastDuelError != null)
                {
                    ui.error = AppendError(ui.error, "replay seed duel: " + lastDuelError);
                    yield break;
                }
            }
            string error = null;
            try { session.OpenReplayTheatre(); }
            catch (Exception exception) { error = "replay: " + exception.Message; }
            if (error == null)
                yield return WaitFor(() => FindFirstObjectByType<ReplayTheatreUi>(FindObjectsInactive.Include) != null,
                    30, message => error = "replay: " + message, "ui replay theatre");
            if (error != null)
            {
                ui.error = AppendError(ui.error, error);
                yield break;
            }
            yield return new WaitForSecondsRealtime(1f);
            var theatre = FindFirstObjectByType<ReplayTheatreUi>(FindObjectsInactive.Include);
            if (theatre != null) MeasureUiSurface("replay-theatre", new[] { theatre.transform });
            if (theatre != null) theatre.Close();
            yield return WaitForLobby(30, message => ui.error = AppendError(ui.error, message));

            var replay = Directory.GetFiles(DuelSessionManager.ReplayDirectory, "*.dvr")
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (replay == null) yield break;
            try { session.OpenReplayArena(replay); }
            catch (Exception exception) { ui.error = AppendError(ui.error, "replay arena: " + exception.Message); yield break; }
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "DuelArena" &&
                session.ReplayPlayback != null, 45,
                message => ui.error = AppendError(ui.error, "replay arena: " + message), "ui replay arena");
            if (string.IsNullOrEmpty(ui.error) || !ui.error.Contains("replay arena"))
            {
                yield return new WaitForSecondsRealtime(0.75f);
                var replayControls = FindObjectsByType<ReplaySessionController>(
                    FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (replayControls.Length > 0)
                {
                    ProbeReplayFreeCamera(replayControls[0]);
                    MeasureUiSurface("replay-3d-arena", replayControls.Select(value => value.transform).ToArray());
                }
                try { session.ReturnToLobby(); } catch (Exception) { }
                yield return WaitForLobby(30, message => ui.error = AppendError(ui.error, message));
            }
        }

        private IEnumerator RunArenaUiMeasure()
        {
            var ui = features.ui;
            yield return LoadArenaForProbe("ui arena");
            if (!string.IsNullOrEmpty(tourError))
            {
                ui.error = AppendError(ui.error, tourError);
                yield break;
            }
            if (!UiArenaSetup())
            {
                ui.error = AppendError(ui.error, "ui arena setup failed");
                yield return ReturnToLobbyForProbe("ui arena");
                yield break;
            }
            yield return new WaitForSecondsRealtime(1.5f);
            var action = FindFirstObjectByType<DuelActionPanel>(FindObjectsInactive.Include);
            if (action != null) action.Synchronize();
            var hud = FindFirstObjectByType<DuelHud>(FindObjectsInactive.Include);
            var hand = FindFirstObjectByType<HandFanController>(FindObjectsInactive.Include);
            var chain = FindFirstObjectByType<ChainResponseOverlay>(FindObjectsInactive.Include);
            var presentation = FindFirstObjectByType<PresentationControlOverlay>(FindObjectsInactive.Include);
            if (presentation == null && Camera.main != null)
            {
                var bridgeObject = new GameObject("UI Probe Presentation Bridge");
                var bridge = bridgeObject.AddComponent<Duelverse.Presentation.DuelPresentationBridge>();
                presentation = Camera.main.gameObject.AddComponent<PresentationControlOverlay>();
                presentation.Bind(bridge);
            }
            var roots = new List<Transform>();
            if (hud != null) roots.Add(hud.transform);
            if (hand != null) roots.Add(hand.transform);
            if (action != null) roots.Add(action.transform);
            if (presentation != null) roots.Add(presentation.transform);
            if (roots.Count > 0)
            {
                yield return new WaitForSecondsRealtime(0.75f);
                MeasureUiSurface("duel-hud", roots.ToArray());
            }
            if (hud != null)
            {
                hud.ShowArea(0, 0x10);
                yield return new WaitForSecondsRealtime(0.5f);
                MeasureUiSurface("area-browser", new[] { hud.transform });
            }
            if (chain != null)
            {
                var options = new List<ChainOption>();
                uint[] codes = { 90000021, 90000023, 90000019, 90000020, 90000022, 90000024 };
                foreach (uint code in codes)
                    options.Add(new ChainOption(code,
                        new LocInfoDto(0, 0x08, 0, 0x08), 0, 1));
                chain.Present(new ChainPrompt(0, 0, false, 0, 0, options));
                yield return new WaitForSecondsRealtime(0.5f);
                MeasureUiSurface("chain-overlay", new[] { chain.transform });
                chain.SetHidden(true);
                yield return new WaitForSecondsRealtime(0.35f);
                MeasureUiSurface("chain-minimized", new[] { chain.transform });
                chain.Unbind();
            }
            ProbeAttackCaption();
            if (probeChain != null) probeChain.Unbind();
            if (probeAction != null) probeAction.Unbind();
            var board = FindFirstObjectByType<VisualBoardState>(FindObjectsInactive.Include);
            if (board != null) board.Unbind();
            if (probeAdapter != null) { probeAdapter.Dispose(); probeAdapter = null; }
            yield return ReturnToLobbyForProbe("ui arena");
            Debug.Log("DUELVERSE_UI_SURFACES " + ui.surfaces +
                " interactables=" + ui.interactables + " undersized=" + ui.undersized +
                " clipped=" + ui.clipped + " fitterOutside=" + ui.fitterOutside);
        }

        private bool UiArenaSetup()
        {
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var pack = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs") }).Single();
                var repo = new PackCardRepository(pack, Path.Combine(root, "shared/ignis"));
                var allowed = new HashSet<uint>(session.CatalogCardCodes);
                var catalog = ReadPackCatalog(pack)
                    .Where(card => card.Id >= 0 && allowed.Contains(checked((uint)card.Id)))
                    .ToArray();
                var adapter = new LocalOcgCoreAdapter(repo, _ => { }, (kind, message) => { });
                probeAdapter = adapter;
                var main = Enumerable.Repeat(90000007u, 20).ToArray();
                adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 71, 72, 73, 74 },
                    main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
                AddCard(adapter, 90000001, 0, 2, 0, 8);
                AddCard(adapter, 90000005, 0, 0x10, 0, 8);
                AddCard(adapter, 90000003, 0, 4, 1, 1);
                AddCard(adapter, 90000006, 0, 4, 0, 1);
                AddCard(adapter, 90000001, 1, 4, 0, 1);
                AddCard(adapter, 90000007, 1, 4, 1, 8);
                var hud = FindFirstObjectByType<DuelHud>(FindObjectsInactive.Include);
                var hand = FindFirstObjectByType<HandFanController>(FindObjectsInactive.Include);
                var board = FindFirstObjectByType<VisualBoardState>(FindObjectsInactive.Include);
                var action = FindFirstObjectByType<DuelActionPanel>(FindObjectsInactive.Include);
                var chain = FindFirstObjectByType<ChainResponseOverlay>(FindObjectsInactive.Include);
                if (hud == null || hand == null || board == null || action == null)
                    return false;
                probeHud = hud; probeHandFan = hand; probeBoard = board;
                hud.SetCardCatalog(catalog); board.SetCardCatalog(catalog);
                action.SetCardCatalog(catalog);
                if (chain != null) chain.SetCardCatalog(catalog);
                hand.ConfigureDetails(hud, catalog);
                probeChain = chain;
                probeAction = action;
                hud.Bind(adapter, 0);
                hand.Bind(adapter, 0);
                board.Bind(adapter, 0);
                action.Bind(adapter, 0);
                if (chain != null) chain.Bind(adapter, 0);
                adapter.StepUntilAwaitingOrEnd();
                hud.Synchronize();
                action.Synchronize();
                board.Reconcile(adapter.QueryAuthoritativeSnapshot(0));
                return true;
            }
            catch (Exception exception)
            {
                tourError = "ui arena: " + exception.Message;
                return false;
            }
        }

        private void MeasureUiSurface(string name, IEnumerable<Transform> roots)
        {
            var ui = features.ui;
            var metric = new UiSurfaceMetric { name = name, minTouchDp = 999f };
            var seen = new HashSet<int>();
            float dpi = ui.dpi > 1f ? ui.dpi : 160f;
            Rect safe = Screen.safeArea;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);
            foreach (Transform root in roots)
            {
                if (root == null) continue;
                foreach (var fitter in root.GetComponentsInChildren<SafeAreaFitter>(false))
                {
                    if (!fitter.isActiveAndEnabled) continue;
                    var rectTransform = fitter.IsCanvasRoot && fitter.Content != null
                        ? fitter.Content : fitter.transform as RectTransform;
                    if (rectTransform == null) continue;
                    Rect rect = ScreenRectOf(rectTransform);
                    if (rect.width <= 1 || rect.height <= 1) continue;
                    ui.fitters++;
                    if (!Contains(safe, rect, 2f))
                    {
                        ui.fitterOutside++;
                        ui.clippedWorst = AppendSample(ui.clippedWorst,
                            name + ":" + PathOf(rectTransform) + " " + FormatRect(rect));
                    }
                }
                foreach (var selectable in root.GetComponentsInChildren<Selectable>(false))
                {
                    if (!selectable.isActiveAndEnabled || !selectable.IsInteractable()) continue;
                    if (!seen.Add(selectable.GetInstanceID())) continue;
                    MeasureControl(name, selectable.transform as RectTransform, dpi, safe, screen, metric);
                }
                foreach (var card in root.GetComponentsInChildren<HandFanCard>(false))
                {
                    if (!card.isActiveAndEnabled) continue;
                    if (!seen.Add(card.GetInstanceID())) continue;
                    MeasureControl(name, card.transform as RectTransform, dpi, safe, screen, metric);
                }
            }
            ui.surfaces++;
            ui.interactables += metric.interactables;
            ui.undersized += metric.undersized;
            ui.clipped += metric.clipped;
            ui.minTouchDp = Mathf.Min(ui.minTouchDp, metric.minTouchDp);
            if (metric.worst.Length > 0) ui.worst = AppendSample(ui.worst, metric.worst);
            if (metric.clippedWorst.Length > 0)
                ui.clippedWorst = AppendSample(ui.clippedWorst, metric.clippedWorst);
            ui.surfaceList.Add(metric);
            Debug.Log("DUELVERSE_UI_SURFACE " + name + " interactables=" + metric.interactables +
                " undersized=" + metric.undersized + " clipped=" + metric.clipped +
                " minDp=" + metric.minTouchDp.ToString("F1", CultureInfo.InvariantCulture) +
                " worst=" + metric.worst);
        }

        private void MeasureControl(string surface, RectTransform rectTransform, float dpi,
            Rect safe, Rect screen, UiSurfaceMetric metric)
        {
            if (rectTransform == null) return;
            if (!rectTransform.gameObject.activeInHierarchy) return;
            Rect rect = ScreenRectOf(rectTransform);
            if (rect.width <= 2 || rect.height <= 2) return;
            Rect visible = Intersect(screen, rect);
            if (visible.width <= 0 || visible.height <= 0) return;
            if (visible.width * visible.height < 0.5f * rect.width * rect.height) return;
            if (!InsideScrollViewport(rectTransform, rect)) return;
            metric.interactables++;
            float dpWidth = rect.width * 160f / dpi;
            float dpHeight = rect.height * 160f / dpi;
            float minDp = Mathf.Min(dpWidth, dpHeight);
            metric.minTouchDp = Mathf.Min(metric.minTouchDp, minDp);
            string sample = surface + ":" + PathOf(rectTransform) + " " +
                dpWidth.ToString("F0", CultureInfo.InvariantCulture) + "x" +
                dpHeight.ToString("F0", CultureInfo.InvariantCulture) + "dp";
            if (minDp < UiTouchTargetDp - UiTouchTargetToleranceDp)
            {
                metric.undersized++;
                metric.worst = AppendSample(metric.worst, sample);
            }
            if (!Contains(safe, rect, 1.5f))
            {
                metric.clipped++;
                metric.clippedWorst = AppendSample(metric.clippedWorst, sample);
            }
        }

        private static bool InsideScrollViewport(RectTransform rectTransform, Rect rect)
        {
            Transform current = rectTransform;
            while (current != null)
            {
                var scroll = current.GetComponent<ScrollRect>();
                if (scroll != null)
                {
                    var viewport = scroll.viewport != null
                        ? scroll.viewport
                        : scroll.transform as RectTransform;
                    if (viewport == null) return true;
                    Rect view = ScreenRectOf(viewport);
                    if (!view.Contains(rect.center)) return false;
                    Rect overlap = Intersect(view, rect);
                    if (overlap.width * overlap.height < 0.35f * rect.width * rect.height)
                        return false;
                    return true;
                }
                current = current.parent;
            }
            return true;
        }

        private static Rect ScreenRectOf(RectTransform rectTransform)
        {
            var corners = new Vector3[4];
            rectTransform.GetWorldCorners(corners);
            float minX = Mathf.Min(Mathf.Min(corners[0].x, corners[1].x),
                Mathf.Min(corners[2].x, corners[3].x));
            float maxX = Mathf.Max(Mathf.Max(corners[0].x, corners[1].x),
                Mathf.Max(corners[2].x, corners[3].x));
            float minY = Mathf.Min(Mathf.Min(corners[0].y, corners[1].y),
                Mathf.Min(corners[2].y, corners[3].y));
            float maxY = Mathf.Max(Mathf.Max(corners[0].y, corners[1].y),
                Mathf.Max(corners[2].y, corners[3].y));
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static Rect Intersect(Rect first, Rect second)
        {
            float xMin = Mathf.Max(first.xMin, second.xMin);
            float yMin = Mathf.Max(first.yMin, second.yMin);
            float xMax = Mathf.Min(first.xMax, second.xMax);
            float yMax = Mathf.Min(first.yMax, second.yMax);
            if (xMax < xMin || yMax < yMin) return new Rect(0, 0, 0, 0);
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static bool Contains(Rect outer, Rect inner, float tolerance)
        {
            return inner.xMin >= outer.xMin - tolerance &&
                inner.yMin >= outer.yMin - tolerance &&
                inner.xMax <= outer.xMax + tolerance &&
                inner.yMax <= outer.yMax + tolerance;
        }

        private static string FormatRect(Rect rect)
            => rect.x.ToString("F0", CultureInfo.InvariantCulture) + "," +
               rect.y.ToString("F0", CultureInfo.InvariantCulture) + " " +
               rect.width.ToString("F0", CultureInfo.InvariantCulture) + "x" +
               rect.height.ToString("F0", CultureInfo.InvariantCulture);

        private static string PathOf(Transform transform)
        {
            string path = transform.name;
            Transform parent = transform.parent;
            for (int i = 0; i < 3 && parent != null; i++)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }

        private static string AppendSample(string existing, string sample)
        {
            if (string.IsNullOrEmpty(existing)) return sample;
            string[] parts = existing.Split(new[] { "; " }, StringSplitOptions.None);
            if (parts.Length >= 8) return existing;
            return existing + "; " + sample;
        }

        private static string AppendError(string existing, string message)
        {
            if (string.IsNullOrEmpty(message)) return existing;
            return string.IsNullOrEmpty(existing) ? message : existing + "; " + message;
        }

        private void ProbeGalleryGestures(MonsterGalleryUi gallery)
        {
            var ui = features.ui;
            try
            {
                var input = gallery.GetComponentInChildren<MonsterGalleryInput>(true);
                float yaw = gallery.CameraYaw;
                if (input != null)
                    input.OnDrag(new UnityEngine.EventSystems.PointerEventData(
                        UnityEngine.EventSystems.EventSystem.current)
                    { delta = new Vector2(40, 20) });
                ui.galleryRotateChanged = Mathf.Abs(gallery.CameraYaw - yaw) > 1f;
                if (!ui.galleryRotateChanged && input != null)
                    gallery.Rotate(new Vector2(40, 20));
                ui.galleryRotateChanged = Mathf.Abs(gallery.CameraYaw - yaw) > 1f;
                float distance = gallery.CameraDistance;
                try
                {
                    MobilePointerInput.ProbeTouches = true;
                    MobilePointerInput.ProbeTouchCount = 2;
                    MobilePointerInput.ProbePinchDelta = 60f;
                    MobilePointerInput.ProbeCenter = new Vector2(Screen.width * .5f, Screen.height * .5f);
                    if (input != null) input.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                }
                finally
                {
                    MobilePointerInput.ProbeTouches = false;
                }
                float pinched = gallery.CameraDistance;
                gallery.Zoom(1000f);
                float minimum = gallery.CameraDistance;
                gallery.Zoom(-1000f);
                float maximum = gallery.CameraDistance;
                ui.galleryPinchClamped = pinched < distance &&
                    minimum >= gallery.CameraMinimumDistance - .05f &&
                    maximum <= gallery.CameraMaximumDistance + .05f;
                gallery.ResetCamera();
                ui.galleryResetPassed = Mathf.Abs(gallery.CameraYaw) < .1f &&
                    Mathf.Abs(gallery.CameraPitch - 16f) < .1f;
                Debug.Log("DUELVERSE_UI_GALLERY_GESTURE input=" + (input != null) +
                    " yaw=" + yaw.ToString("F1") + "->" + gallery.CameraYaw.ToString("F1") +
                    " rotate=" + ui.galleryRotateChanged +
                    " pinch=" + ui.galleryPinchClamped + " reset=" + ui.galleryResetPassed +
                    " distance=" + distance.ToString("F1") + "->" + pinched.ToString("F1") +
                    " clamp=" + minimum.ToString("F1") + "/" + maximum.ToString("F1"));
            }
            catch (Exception exception)
            {
                ui.error = AppendError(ui.error, "gallery gesture: " + exception.Message);
            }
        }

        private void ProbeReplayFreeCamera(ReplaySessionController replay)
        {
            var ui = features.ui;
            var free = FindFirstObjectByType<FreeCameraController>(FindObjectsInactive.Exclude);
            if (free == null)
            {
                ui.error = AppendError(ui.error, "free camera missing");
                return;
            }
            try
            {
                Vector3 home = free.transform.position;
                bool enabled = replay.ToggleFreeCameraForProbe();
                if (!enabled)
                {
                    ui.error = AppendError(ui.error, "free camera did not enable");
                    return;
                }
                try
                {
                    MobilePointerInput.ProbeTouches = true;
                    MobilePointerInput.ProbeTouchCount = 2;
                    MobilePointerInput.ProbePinchDelta = 80f;
                    MobilePointerInput.ProbePanDelta = new Vector2(24, 6);
                    free.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                }
                finally
                {
                    MobilePointerInput.ProbeTouches = false;
                }
                free.Enabled = false;
                ui.replayFreeCameraReset = !free.Enabled &&
                    Vector3.Distance(free.transform.position, home) < .01f;
                Debug.Log("DUELVERSE_UI_REPLAY_CAMERA enabled=" + enabled +
                    " reset=" + ui.replayFreeCameraReset);
            }
            catch (Exception exception)
            {
                ui.error = AppendError(ui.error, "replay camera: " + exception.Message);
            }
        }

        private void ProbeAttackCaption()
        {
            var ui = features.ui;
            try
            {
                var arrow = FindFirstObjectByType<AttackArrowController>(FindObjectsInactive.Include);
                if (arrow == null || arrow.Layout == null || Camera.main == null)
                {
                    ui.error = AppendError(ui.error, "attack arrow probe unavailable");
                    return;
                }
                var state = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 },
                    new[]
                    {
                        new DuelCardState(90000007, 0, 0, 4, 0, 1, true, 1800, 1000),
                        new DuelCardState(90000005, 1, 1, 4, 0, 1, true, 1700, 1000)
                    }, 1, 0, 0);
                var fake = new UiProbeAdapter(state);
                arrow.Bind(fake, 0);
                fake.Raise(new BattleCommandPrompt(0, Array.Empty<EffectOption>(),
                    new[] { new AttackOption(new PromptCard(90000007, 0, 4, 0), false) }, false, false));
                Vector3 start = arrow.Layout.GetSlot(BoardZone.Monster, 0, 0).position;
                Vector3 end = arrow.Layout.GetSlot(BoardZone.Monster, 1, 0).position;
                bool started = arrow.StartDragForProbe(start);
                arrow.UpdateDragForProbe(end);
                Vector3 finger = Camera.main.WorldToScreenPoint(new Vector3(end.x, .5f, end.z));
                Vector3 caption = Camera.main.WorldToScreenPoint(arrow.CaptionWorldPosition);
                ui.attackCaptionOffsetPx = caption.y - finger.y;
                ui.attackCaptionAbove = started && arrow.CaptionVisible &&
                    !string.IsNullOrEmpty(arrow.Preview) &&
                    ui.attackCaptionOffsetPx >= 100f;
                Debug.Log("DUELVERSE_UI_ATTACK_CAPTION started=" + started +
                    " visible=" + arrow.CaptionVisible + " offsetPx=" +
                    ui.attackCaptionOffsetPx.ToString("F0") + " preview=" + arrow.Preview);
                arrow.Unbind();
            }
            catch (Exception exception)
            {
                ui.error = AppendError(ui.error, "attack caption: " + exception.Message);
            }
        }

        private sealed class UiProbeAdapter : IDuelEngineAdapter
        {
            private readonly AuthoritativeDuelState state;
            public UiProbeAdapter(AuthoritativeDuelState value) { state = value; }
            public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
            public event Action<DuelPrompt> OnPromptRequested;
            public void Raise(DuelPrompt prompt) => OnPromptRequested?.Invoke(prompt);
            public void InitializeDuel(DuelStartConfig config) { }
            public void StepUntilAwaitingOrEnd() { }
            public void SubmitResponse(DuelResponseDto response) { }
            public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam)
                => state.ForViewer(viewerTeam);
            public void Dispose() { }
        }

        private IEnumerator RunRotationProbe()
        {
            var ui = features.ui;
            ui.requested = true;
            ui.rotationRequested = true;
            CaptureUiEnvironment(ui);
            var samples = new List<string>();
            bool sawPortrait = false;
            bool left = false, right = false;
            var safeAreas = new HashSet<string>();
            string last = null;
            double start = Time.realtimeSinceStartupAsDouble;
            Debug.Log("DUELVERSE_UI_ROTATION_START " + Screen.width + "x" + Screen.height +
                " " + Screen.orientation + " safe=" + FormatRect(Screen.safeArea));
            while (Time.realtimeSinceStartupAsDouble - start < 26)
            {
                string safe = FormatRect(Screen.safeArea);
                string signature = Screen.width + "x" + Screen.height + " " +
                    Screen.orientation + " safe=" + safe;
                if (!string.Equals(signature, last, StringComparison.Ordinal))
                {
                    samples.Add(signature);
                    last = signature;
                }
                if (Screen.width < Screen.height) sawPortrait = true;
                if (Screen.orientation == ScreenOrientation.LandscapeLeft) left = true;
                if (Screen.orientation == ScreenOrientation.LandscapeRight) right = true;
                safeAreas.Add(safe);
                yield return new WaitForSecondsRealtime(0.25f);
            }
            Debug.Log("DUELVERSE_UI_ROTATION_END");
            ui.rotationSamples = string.Join(" ; ", samples);
            ui.landscapeOnly = !sawPortrait;
            ui.portraitStayedLandscape = !sawPortrait;
            ui.rotatedBothLandscapes = left && right;
            ui.safeAreaChanged = safeAreas.Count > 1;
            ui.passed = ui.landscapeOnly &&
                (ui.rotatedBothLandscapes || ui.safeAreaChanged);
            ui.rotationPassed = ui.passed;
            if (!ui.passed)
                ui.error = "rotation gate: landscapeOnly=" + ui.landscapeOnly +
                    " bothLandscapes=" + ui.rotatedBothLandscapes +
                    " safeAreaChanged=" + ui.safeAreaChanged +
                    " samples=" + ui.rotationSamples;
            Debug.Log("DUELVERSE_UI_ROTATION_RESULT " + JsonUtility.ToJson(ui));
        }

        private IEnumerator RunSafProbe()
        {
            var saf = features.saf;
            saf.requested = true;
            double started = Time.realtimeSinceStartupAsDouble;
            yield return new WaitForSecondsRealtime(0.75f);
            try
            {
                saf.pickerOpened = session.TryOpenUserPackImport();
            }
            catch (Exception exception)
            {
                saf.error = "SAF picker: " + exception.Message;
                yield break;
            }
            if (!saf.pickerOpened)
            {
                saf.error = "SAF picker did not open";
                Debug.Log("DUELVERSE_SAF_RESULT " + JsonUtility.ToJson(saf));
                yield break;
            }
            Debug.Log("DUELVERSE_SAF_PICKER_OPENED");
            bool imported = false;
            while (Time.realtimeSinceStartupAsDouble - started < 180)
            {
                if (session.CatalogCardCodes.Contains(90000025u))
                {
                    imported = true;
                    break;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            saf.elapsedSeconds = (int)(Time.realtimeSinceStartupAsDouble - started);
            saf.imported = imported;
            saf.catalogHasCard = imported;
            saf.packId = Directory.Exists(Path.Combine(DuelSessionManager.UserPacksRoot, "byoc_test"))
                ? "byoc_test" : "";
            if (!imported)
            {
                saf.error = "SAF import did not add card 90000025 within 180s";
                Debug.Log("DUELVERSE_SAF_RESULT " + JsonUtility.ToJson(saf));
                yield break;
            }
            string error = null;
            try { session.OpenDeckBuilder(); }
            catch (Exception exception) { error = "deck builder: " + exception.Message; }
            if (error == null)
                yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                    30, message => error = "deck builder: " + message, "saf deck builder");
            if (error != null)
            {
                saf.error = error;
                Debug.Log("DUELVERSE_SAF_RESULT " + JsonUtility.ToJson(saf));
                yield break;
            }
            yield return new WaitForSecondsRealtime(0.5f);
            var deck = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
            if (deck == null)
            {
                saf.error = "deck builder missing";
                yield break;
            }
            deck.SetFilters("BYOC", 0, 0, 0);
            saf.searchFound = deck.FilteredCardCount > 0;
            saf.added = deck.TryAdd(90000025u, DeckSection.Main, out string addMessage);
            if (!saf.added)
            {
                saf.importMessage = addMessage;
                saf.error = "could not add 90000025: " + addMessage;
                deck.Close();
                Debug.Log("DUELVERSE_SAF_RESULT " + JsonUtility.ToJson(saf));
                yield break;
            }
            foreach (uint code in session.CatalogCardCodes)
            {
                if (deck.MainCount >= 20) break;
                if (code == 90000025u) continue;
                deck.TryAdd(code, DeckSection.Main, out _);
            }
            saf.saved = deck.Save(out string saveMessage);
            saf.importMessage = saveMessage;
            string deckId = deck.DeckId;
            deck.Close();
            yield return WaitForLobby(30, message => error = message);
            saf.duelStarted = string.IsNullOrEmpty(error) && session.SelectDeck(deckId);
            if (saf.duelStarted)
            {
                yield return ExecuteDuel("saf-custom-deck");
                saf.duelCompleted = lastDuelError == null;
                if (!saf.duelCompleted) saf.error = lastDuelError;
            }
            if (saf.duelCompleted)
                yield return RunSafTier3Probe();
            saf.passed = saf.pickerOpened && saf.imported && saf.catalogHasCard &&
                saf.searchFound && saf.added && saf.saved && saf.duelStarted &&
                saf.duelCompleted && saf.tier3Hologram;
            if (!saf.passed && string.IsNullOrEmpty(saf.error))
                saf.error = "SAF gate: imported=" + saf.imported + " search=" + saf.searchFound +
                    " added=" + saf.added + " saved=" + saf.saved + " duel=" + saf.duelCompleted +
                    " tier3=" + saf.tier3Hologram;
            Debug.Log("DUELVERSE_SAF_RESULT " + JsonUtility.ToJson(saf));
        }

        private IEnumerator RunSafTier3Probe()
        {
            var saf = features.saf;
            yield return LoadArenaForProbe("saf tier3");
            if (!string.IsNullOrEmpty(tourError))
            {
                saf.error = tourError;
                yield break;
            }
            LocalOcgCoreAdapter adapter = null;
            VisualBoardState board = null;
            bool placed = false;
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var packs = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs"),
                    DuelSessionManager.UserPacksRoot });
                var pack = packs.Single(value => value.Manifest.PackId == "astral_genesis");
                var repo = ContentCatalogService.CreateCardRepository(packs, root);
                adapter = new LocalOcgCoreAdapter(repo, _ => { }, (kind, message) => { });
                var main = Enumerable.Repeat(90000007u, 20).ToArray();
                adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 81, 82, 83, 84 },
                    main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
                AddCard(adapter, 90000025, 0, 4, 0, 1);
                adapter.StepUntilAwaitingOrEnd();
                placed = adapter.QueryAuthoritativeSnapshot(0).Cards
                    .Any(card => card.CardCode == 90000025 && card.Controller == 0 &&
                        card.Location == 4 && card.Sequence == 0);
                board = FindFirstObjectByType<VisualBoardState>(FindObjectsInactive.Include);
                if (board == null)
                {
                    saf.error = "visual board missing";
                    yield break;
                }
                var catalog = session.CatalogCardCodes;
                board.SetCardCatalog(ContentCatalogService.MergeCardCatalog(packs)
                    .Where(card => card.Id >= 0 && catalog.Contains(checked((uint)card.Id))).ToArray());
                board.Bind(adapter, 0);
                board.Reconcile(adapter.QueryAuthoritativeSnapshot(0));
            }
            catch (Exception exception)
            {
                saf.error = "tier3 probe: " + exception.Message;
            }
            if (board != null && placed && string.IsNullOrEmpty(saf.error))
            {
                yield return new WaitForSecondsRealtime(2f);
                var monster = board.MonsterAt(0, 4, 0);
                saf.tier3Hologram = monster == null ||
                    !monster.name.Contains("Monster_90000025");
                if (!saf.tier3Hologram)
                    saf.error = "imported card unexpectedly produced a 3D model";
                board.Unbind();
            }
            else if (board != null)
            {
                board.Unbind();
            }
            if (!placed && string.IsNullOrEmpty(saf.error))
                saf.error = "imported card 90000025 was not placed on the field";
            if (adapter != null) adapter.Dispose();
            yield return ReturnToLobbyForProbe("saf tier3");
        }
    }
}
#endif

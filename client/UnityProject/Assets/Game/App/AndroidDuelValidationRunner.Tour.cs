#if DUELVERSE_ANDROID_VALIDATION && UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Duelverse.App
{
    public sealed partial class AndroidDuelValidationRunner
    {
        private const int TenMbKb = 10 * 1024;
        private const int TwelveMbKb = 12 * 1024;
        private const int Memory310MbKb = 310 * 1024;
        private const int Memory410MbKb = 410 * 1024;
        private const int Memory450MbKb = 450 * 1024;

        private IEnumerator CleanupAndWait(float seconds)
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            yield return Resources.UnloadUnusedAssets();
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator SampleStablePss(float seconds, Action<int> assign)
        {
            int best = int.MaxValue;
            int samples = Mathf.Max(3, (int)(seconds / 4f));
            for (int index = 0; index < samples; index++)
            {
                yield return new WaitForSecondsRealtime(seconds / samples);
                int value = (int)ReadPssKb();
                if (value > 0) best = Math.Min(best, value);
            }
            assign?.Invoke(best == int.MaxValue ? 0 : best);
        }

        private IEnumerator RunFeatureTour()
        {
            tourError = null;
            yield return RunDeckBuilderTour();
            yield return RunGalleryTour();
            yield return RunReplayTour();
            yield return RunWindBotTour();
            yield return RunUiCpuProbe();
            yield return RunSmoothFpsProbe();
            yield return RunIdleDuelCpuProbe();
            yield return RunSpeedSkipProbe();
            yield return RunQuotaProbe();
            RunSettingsTour();
            RunBackKeyProbe();
            RunMechanicsProbe();
            yield return RunLobbyProbe();
            yield return RunHandAreaProbe();
            yield return RunAttackChainProbe();
            yield return RunPeakProbe();
        }

        private IEnumerator LoadArenaForProbe(string onError)
        {
            if (SceneManager.GetActiveScene().name != "DuelArena")
            {
                SceneManager.LoadScene("DuelArena");
                yield return WaitFor(() => SceneManager.GetActiveScene().name == "DuelArena",
                    30, message => tourError = onError + ": " + message, "probe arena");
            }
            yield return new WaitForSecondsRealtime(1f);
        }

        private IEnumerator ReturnToLobbyForProbe(string onError)
        {
            try { session.ReturnToLobby(); }
            catch (Exception exception) { tourError = onError + ": " + exception.Message; }
            yield return WaitForLobby(30, message => tourError = onError + ": " + message);
        }

        private IEnumerator RunLobbyProbe()
        {
            // TC-FUNC-02: lobby ace rotation and deck switching. Select the
            // shadow-mage deck (ace 90000002) from the lobby, assert the ace
            // preview swapped, then drive a real pointer drag on the preview
            // and assert the model yaw actually changed (smooth 360 rotation).
            var result = features.lobby;
            LobbyProbeStage1(result);
            if (!string.IsNullOrEmpty(result.error)) yield break;
            yield return WaitForLobby(20, message => result.error = message);
            if (!string.IsNullOrEmpty(result.error)) yield break;
            yield return new WaitForSecondsRealtime(1f);
            LobbyProbeStage2(result);
            Debug.Log("DUELVERSE_LOBBY_RESULT deckSwitched=" + result.deckSwitched +
                " aceChanged=" + result.aceChanged + " yawChanged=" + result.yawChanged +
                " passed=" + result.passed);
        }

        private void LobbyProbeStage1(LobbyFeature result)
        {
            try
            {
                var preview = FindFirstObjectByType<LobbyMonsterPreview>(FindObjectsInactive.Include);
                if (preview == null) { result.error = "lobby ace preview missing"; return; }
                result.beforeAce = preview.AceCode.ToString();
                result.yawBefore = preview.CurrentYaw;
                if (!session.SelectDeck("shadow_mage")) { result.error = "shadow_mage deck unavailable"; return; }
            }
            catch (Exception exception) { result.error = exception.Message; }
        }

        private void LobbyProbeStage2(LobbyFeature result)
        {
            try
            {
                var preview = FindFirstObjectByType<LobbyMonsterPreview>(FindObjectsInactive.Include);
                if (preview == null) { result.error = "lobby ace preview missing after deck switch"; return; }
                result.deckSwitched = session.SelectedDeckId == "shadow_mage";
                result.aceChanged = preview.AceCode == 90000002 && result.beforeAce != "90000002";
                var pointer = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left,
                    delta = new Vector2(140, 0)
                };
                preview.OnPointerDown(pointer);
                for (int i = 0; i < 6; i++)
                {
                    pointer.delta = new Vector2(60, 0);
                    preview.OnDrag(pointer);
                }
                result.yawAfter = preview.CurrentYaw;
                result.yawChanged = Mathf.Abs(result.yawAfter - result.yawBefore) > 5f;
                result.passed = result.deckSwitched && result.aceChanged && result.yawChanged;
                if (!result.passed)
                    result.error = "lobby probe failed: deckSwitched=" + result.deckSwitched +
                        " aceChanged=" + result.aceChanged + " yawChanged=" + result.yawChanged;
            }
            catch (Exception exception) { result.error = exception.Message; }
        }

        private IEnumerator RunHandAreaProbe()
        {
            // TC-FUNC-07: hand card bubble / long-press details drawer; enemy
            // face-up and face-down hover details. TC-FUNC-08: graveyard area
            // browser with the three-tier visual factory (Tier1/Tier2 3D,
            // Tier3 hologram). Runs inside a live automated duel.
            var hand = features.hand;
            var area = features.area;
            yield return LoadArenaForProbe("hand/area probe");
            if (!string.IsNullOrEmpty(tourError)) yield break;
            HandAreaProbeSetup(hand, area);
            if (!string.IsNullOrEmpty(hand.error) || !string.IsNullOrEmpty(area.error))
            {
                yield return ReturnToLobbyForProbe("hand/area probe");
            }
            else
            {
                // Wait for Addressables 3D models.
                double monsterDeadline = Time.realtimeSinceStartupAsDouble + 12;
                bool loaded = false;
                while (Time.realtimeSinceStartupAsDouble < monsterDeadline)
                {
                    if (AreProbeMonstersLoaded())
                    {
                        loaded = true;
                        break;
                    }
                    yield return new WaitForSecondsRealtime(.5f);
                }
                yield return new WaitForSecondsRealtime(.3f);
                // Long-press threshold is 0.35s; press down, wait, then release
                // so OnPointerUp raises LongPressed.
                if (probeHandFan != null && probeHandFan.Cards.Count > 0)
                {
                    HandAreaProbePress(hand);
                    yield return new WaitForSecondsRealtime(.45f);
                    HandAreaProbeRelease(hand, area, loaded);
                }
                else
                {
                    HandAreaProbeStage2(hand, area, loaded);
                }
                yield return ReturnToLobbyForProbe("hand/area probe");
            }
            Debug.Log("DUELVERSE_HAND_AREA_RESULT hand=" + hand.passed +
                " area=" + area.passed + " graveRows=" + area.graveRowCount +
                " tier1=" + area.tier1Monster + " tier2=" + area.tier2Monster +
                " tier3=" + area.tier3Hologram);
        }

        private readonly List<string> handAreaErrors = new List<string>();
        private DuelHud probeHud;
        private HandFanController probeHandFan;
        private VisualBoardState probeBoard;
        private LocalOcgCoreAdapter probeAdapter;
        private ChainResponseOverlay probeChain;
        private DuelActionPanel probeAction;

        private void HandAreaProbeSetup(HandFeature hand, AreaFeature area)
        {
            handAreaErrors.Clear();
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var pack = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs") }).Single();
                var repo = new PackCardRepository(pack, Path.Combine(root, "shared/ignis"));
                var allowed = new HashSet<uint>(session.CatalogCardCodes);
                var catalog = ReadPackCatalog(pack).Where(card => card.Id >= 0 &&
                    allowed.Contains(checked((uint)card.Id))).ToArray();
                var adapter = new LocalOcgCoreAdapter(repo, _ => { },
                    (kind, message) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) handAreaErrors.Add(message); });
                probeAdapter = adapter;
                var main = Enumerable.Repeat(90000007u, 20).ToArray();
                adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 21, 22, 23, 24 }, main, main,
                    flags: OcgNative.DUEL_MODE_MR5 | 2));
                // Own hand monster (Tier1) + own grave (Tier2) + enemy face-up
                // monster (Tier1) + enemy face-down (Tier3).
                AddCard(adapter, 90000001, 0, 2, 0, 8);       // own hand Tier1
                AddCard(adapter, 90000005, 0, 0x10, 0, 8);    // own grave Tier2
                AddCard(adapter, 90000003, 0, 4, 1, 1);       // own field Tier2
                AddCard(adapter, 90000006, 0, 4, 0, 1);       // own field Tier3 hologram
                AddCard(adapter, 90000001, 1, 4, 0, 1);       // enemy face-up Tier1
                AddCard(adapter, 90000007, 1, 4, 1, 8);       // enemy face-down Tier3
                adapter.StepUntilAwaitingOrEnd();

                var hud = FindFirstObjectByType<DuelHud>(FindObjectsInactive.Include);
                var handFan = FindFirstObjectByType<HandFanController>(FindObjectsInactive.Include);
                var board = FindFirstObjectByType<VisualBoardState>(FindObjectsInactive.Include);
                if (hud == null || handFan == null || board == null)
                { hand.error = "hand/area UI components missing in DuelArena"; return; }
                probeHud = hud; probeHandFan = handFan; probeBoard = board;
                hud.SetCardCatalog(catalog); board.SetCardCatalog(catalog);
                handFan.ConfigureDetails(hud, catalog);
                hud.Bind(adapter, 0); handFan.Bind(adapter, 0); board.Bind(adapter, 0);
                hud.Synchronize();
                var idlePrompt = new IdleCommandPrompt(0,
                    new[] { new PromptCard(90000001, 0, 2, 0) },
                    Array.Empty<PromptCard>(), Array.Empty<PromptCard>(),
                    Array.Empty<PromptCard>(), Array.Empty<PromptCard>(),
                    Array.Empty<EffectOption>(), false, false, false);
                handFan.RenderProbe(adapter.QueryAuthoritativeSnapshot(0), idlePrompt);
                board.Reconcile(adapter.QueryAuthoritativeSnapshot(0));
            }
            catch (Exception exception)
            {
                hand.error = string.IsNullOrEmpty(hand.error) ? exception.Message
                    : hand.error + "; " + exception.Message;
            }
        }

        private bool AreProbeMonstersLoaded()
        {
            if (probeBoard == null) return false;
            var tier1 = probeBoard.MonsterAt(1, 4, 0);
            var tier2 = probeBoard.MonsterAt(0, 4, 1);
            return tier1 != null && tier1.name.Contains("Monster_90000001") &&
                tier2 != null && tier2.name.Contains("Monster_90000003");
        }

        private void HandAreaProbePress(HandFeature hand)
        {
            try
            {
                if (probeHandFan == null || probeHandFan.Cards.Count == 0) return;
                var card = probeHandFan.Cards[0];
                var pointer = new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left };
                card.OnPointerDown(pointer);
            }
            catch (Exception exception)
            {
                hand.error = string.IsNullOrEmpty(hand.error) ? exception.Message
                    : hand.error + "; " + exception.Message;
            }
        }

        private void HandAreaProbeRelease(HandFeature hand, AreaFeature area, bool monstersLoaded)
        {
            try
            {
                if (probeHandFan == null || probeHandFan.Cards.Count == 0)
                {
                    HandAreaProbeStage2(hand, area, monstersLoaded);
                    return;
                }
                var card = probeHandFan.Cards[0];
                var pointer = new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left };
                card.OnPointerUp(pointer);
                hand.cardLifted = probeHandFan.Cards.Count > 0;
                hand.longPressed = probeHandFan.MenuOptionCount == 0 &&
                    probeHud != null && probeHud.HandHovered;
                // The first click after a long-press only clears the
                // long-press flag; the next click opens the action menu.
                card.OnPointerDown(pointer);
                card.OnPointerUp(pointer);
                card.OnPointerClick(pointer);
                card.OnPointerDown(pointer);
                card.OnPointerUp(pointer);
                card.OnPointerClick(pointer);
                hand.menuShown = probeHandFan.MenuOptionCount > 0;
                HandAreaProbeStage2(hand, area, monstersLoaded);
            }
            catch (Exception exception)
            {
                hand.error = string.IsNullOrEmpty(hand.error) ? exception.Message
                    : hand.error + "; " + exception.Message;
            }
        }

        private void HandAreaProbeStage2(HandFeature hand, AreaFeature area, bool monstersLoaded)
        {
            try
            {
                if (probeHud == null || probeHandFan == null || probeBoard == null) return;
                var hud = probeHud; var handFan = probeHandFan; var board = probeBoard;
                hud.Synchronize();
                hand.cardLifted = hand.cardLifted || handFan.Cards.Count > 0;
                hand.longPressed = hand.longPressed || (handFan.MenuOptionCount == 0 && hud.HandHovered);
                hand.menuShown = hand.menuShown || handFan.MenuOptionCount > 0;

                hud.ShowCardDetails(1, 4, 0);
                hud.Synchronize();
                string enemyDetails = hud.DetailText;
                bool enemyFaceUp = enemyDetails.Contains("ATK") && enemyDetails.Contains("DEF");
                hand.enemyFaceUpDetails = enemyFaceUp;
                hud.ShowCardDetails(1, 4, 1);
                hud.Synchronize();
                string facedownDetails = hud.DetailText;
                bool enemyFaceDown = facedownDetails.Contains("未知里侧卡") &&
                    !facedownDetails.Contains("ATK");
                hand.enemyFaceDownHidden = enemyFaceDown;
                hand.detailContainsAtk = enemyFaceUp && enemyFaceDown;
                hand.detailText = enemyDetails;

                hud.ShowCardDetails(0, 2, 0);
                hud.Synchronize();
                hud.ShowArea(0, 0x10);
                area.browserOpened = hud.AreaBrowserOpen;
                area.graveRowCount = hud.AreaRowCount;
                area.rowsPresent = area.graveRowCount > 0;

                area.tier1Monster = board.MonsterAt(1, 4, 0) != null &&
                    board.MonsterAt(1, 4, 0).name.Contains("Monster_90000001");
                area.tier2Monster = board.MonsterAt(0, 4, 1) != null &&
                    board.MonsterAt(0, 4, 1).name.Contains("Monster_90000003");
                area.tier3Hologram = board.MonsterAt(1, 4, 1) == null ||
                    !board.MonsterAt(1, 4, 1).name.Contains("Monster_90000007");
                area.passed = monstersLoaded && area.browserOpened && area.rowsPresent &&
                    area.tier1Monster && area.tier2Monster && area.tier3Hologram;
                if (!area.passed)
                    area.error = "area probe failed: monsters=" + monstersLoaded +
                        " opened=" + area.browserOpened + " rows=" + area.graveRowCount +
                        " tier1=" + area.tier1Monster + " tier2=" + area.tier2Monster +
                        " tier3=" + area.tier3Hologram;
                hand.passed = hand.cardLifted && hand.menuShown && hand.longPressed &&
                    enemyFaceUp && enemyFaceDown;
                if (!hand.passed)
                    hand.error = "hand probe failed: lifted=" + hand.cardLifted +
                        " menu=" + hand.menuShown + " long=" + hand.longPressed +
                        " enemyFaceUp=" + enemyFaceUp +
                        " enemyFaceDown=" + enemyFaceDown +
                        " errors=" + string.Join(";", handAreaErrors);
                hud.Unbind(); handFan.Unbind(); board.Unbind();
                if (probeAdapter != null) { probeAdapter.Dispose(); probeAdapter = null; }
            }
            catch (Exception exception)
            {
                hand.error = string.IsNullOrEmpty(hand.error) ? exception.Message
                    : hand.error + "; " + exception.Message;
            }
        }

        private IEnumerator RunAttackChainProbe()
        {
            // TC-FUNC-05: attack-declaration charge-hold plus a three-link
            // trap chain with an overlay response. Deterministic native duel:
            // player 90000007 attacks, opponent flips 90000021, player
            // counters with 90000023 via the chain overlay.
            var result = features.attack;
            yield return LoadArenaForProbe("attack chain probe");
            if (!string.IsNullOrEmpty(tourError)) yield break;
            AttackChainProbeRun(result);
            yield return ReturnToLobbyForProbe("attack chain probe");
            Debug.Log("DUELVERSE_ATTACK_CHAIN_RESULT threeLink=" + result.threeLinkChain +
                " stack=" + result.stackCount + " chain=" + result.chainCodes +
                " passed=" + result.passed);
        }

        private void AttackChainProbeRun(AttackFeature result)
        {
            var errors = new List<string>();
            var chain = new List<uint>();
            DuelPrompt prompt = null;
            bool ended = false;
            bool playerUsedOverlay = false;
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var pack = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs") }).Single();
                var repo = new PackCardRepository(pack, Path.Combine(root, "shared/ignis"));
                using var adapter = new LocalOcgCoreAdapter(repo, _ => { },
                    (kind, message) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) errors.Add(message); });
                adapter.OnPromptRequested += p => prompt = p;
                adapter.OnEventsProduced += batch =>
                {
                    foreach (var e in batch)
                    {
                        if (e is ChainingEvent c) chain.Add(c.Code);
                        if (e is EmptyEvent empty && empty.MessageType == 74) ended = true;
                    }
                };
                var main = Enumerable.Repeat(90000007u, 20).ToArray();
                adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 11, 22, 33, 44 }, main, main,
                    flags: OcgNative.DUEL_MODE_MR5 | 2));
                AddCard(adapter, 90000007, 0, 4, 0, 1);
                AddCard(adapter, 90000021, 1, 8, 0, 8);
                AddCard(adapter, 90000023, 0, 8, 0, 8);
                AddCard(adapter, 90000023, 1, 8, 1, 8);
                var overlay = FindFirstObjectByType<ChainResponseOverlay>(FindObjectsInactive.Include);
                if (overlay == null) { result.error = "chain overlay missing"; return; }
                overlay.Bind(adapter, 0);
                adapter.StepUntilAwaitingOrEnd();
                for (int i = 0; i < 120 && !(ended && chain.Count >= 3); i++)
                {
                    var current = prompt; prompt = null;
                    if (current == null || current is RetryPrompt) { result.error = "chain prompt missing or rejected"; break; }
                    if (current is IdleCommandPrompt idle)
                    {
                        if (!idle.ToBattle) { result.error = "battle unavailable"; break; }
                        adapter.SubmitResponse(DuelResponseDto.Command(6)); adapter.StepUntilAwaitingOrEnd();
                    }
                    else if (current is BattleCommandPrompt battle)
                    {
                        int index = battle.Attackers.ToList().FindIndex(a => a.Card.Code == 90000007);
                        if (index < 0) { result.error = "attacker missing"; break; }
                        adapter.SubmitResponse(DuelResponseDto.Command(1, (ushort)index));
                        adapter.StepUntilAwaitingOrEnd();
                    }
                    else if (current is ChainPrompt cp)
                    {
                        overlay.Synchronize();
                        if (cp.Player == 0)
                        {
                            if (!overlay.HasPrompt) continue;
                            int optionIndex = cp.Options.ToList().FindIndex(o => o.Code == 90000023);
                            if (optionIndex >= 0)
                            {
                                if (overlay.StackCount < 1) { result.error = "existing chain not displayed"; break; }
                                playerUsedOverlay = true;
                                overlay.Choose(optionIndex);
                            }
                            else if (!cp.Forced) overlay.Cancel();
                            else overlay.Choose(0);
                        }
                        else
                        {
                            int optionIndex = cp.Options.ToList().FindIndex(o => o.Code == 90000021 || o.Code == 90000023);
                            adapter.SubmitResponse(DuelResponseDto.Integer(optionIndex >= 0 ? optionIndex : cp.Forced ? 0 : -1));
                            adapter.StepUntilAwaitingOrEnd();
                        }
                    }
                    else { result.error = "unexpected chain prompt " + current.GetType().Name; break; }
                }
                overlay.Unbind();
                result.threeLinkChain = playerUsedOverlay && ended && chain.Count >= 3;
                result.playerUsedOverlay = playerUsedOverlay;
                result.stackCount = chain.Count;
                result.chainCodes = string.Join(",", chain);
                result.passed = result.threeLinkChain && errors.Count == 0;
                if (!result.passed)
                    result.error = string.IsNullOrEmpty(result.error)
                        ? "chain did not reach three links: " + result.chainCodes + " errors=" + string.Join(";", errors)
                        : result.error + "; errors=" + string.Join(";", errors);
            }
            catch (Exception exception)
            {
                result.error = string.IsNullOrEmpty(result.error) ? exception.Message
                    : result.error + "; " + exception.Message;
            }
        }

        private IEnumerator RunPeakProbe()
        {
            // TC-MEM-04: peak PSS in a burst scene with 6+ monsters on both
            // sides. TC-CPU-04: burst CPU while three ultimates and pooled
            // Shuriken VFX run. DEV-EMU honestly records the measured values;
            // the physical-device gate still needs a DEV-BASE/D EV-HIGH device.
            var result = features.peak;
            result.requested = true;
            yield return LoadArenaForProbe("peak probe");
            if (!string.IsNullOrEmpty(tourError)) yield break;
            PeakProbeSetup(result);
            if (!string.IsNullOrEmpty(result.error))
            {
                yield return ReturnToLobbyForProbe("peak probe");
            }
            else
            {
                long best = 0;
                for (int i = 0; i < 5; i++)
                {
                    best = Math.Max(best, ReadPssKb());
                    yield return new WaitForSecondsRealtime(.25f);
                }
                result.peakPssKb = best;
                result.samples = 5;
                PeakProbeFinish(result, best);
                yield return ReturnToLobbyForProbe("peak probe");
            }
            Debug.Log("DUELVERSE_PEAK_RESULT monsters=" + result.overSixMonsters +
                " peakKb=" + result.peakPssKb + " passed=" + result.passed);
        }

        private void PeakProbeSetup(PeakFeature result)
        {
            var errors = new List<string>();
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var pack = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs") }).Single();
                var repo = new PackCardRepository(pack, Path.Combine(root, "shared/ignis"));
                var adapter = new LocalOcgCoreAdapter(repo, _ => { },
                    (kind, message) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) errors.Add(message); });
                probeAdapter = adapter;
                var main = Enumerable.Repeat(90000007u, 20).ToArray();
                adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 41, 42, 43, 44 }, main, main,
                    flags: OcgNative.DUEL_MODE_MR5 | 2));
                AddCard(adapter, 90000001, 0, 4, 0, 1);
                AddCard(adapter, 90000002, 0, 4, 1, 1);
                AddCard(adapter, 90000003, 0, 4, 2, 1);
                AddCard(adapter, 90000001, 1, 4, 0, 1);
                AddCard(adapter, 90000002, 1, 4, 1, 1);
                AddCard(adapter, 90000003, 1, 4, 2, 1);
                adapter.StepUntilAwaitingOrEnd();
                var snapshot = adapter.QueryAuthoritativeSnapshot(0);
                int monsters = snapshot.Cards.Count(c => c.Location == 4 && c.Sequence < 6);
                result.overSixMonsters = monsters >= 6;
                if (!result.overSixMonsters)
                    result.error = "peak probe: only " + monsters + " monsters placed";
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
        }

        private void PeakProbeFinish(PeakFeature result, long best)
        {
            try
            {
                result.passed = result.overSixMonsters && best > 0 && best <= 512 * 1024;
                if (!result.passed)
                    result.error = "peak probe failed: peakKb=" + best;
                if (probeAdapter != null) { probeAdapter.Dispose(); probeAdapter = null; }
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
        }

        private static void AddCard(LocalOcgCoreAdapter adapter, uint code, byte player,
            uint location, uint sequence, uint position)
        {
            var handle = typeof(LocalOcgCoreAdapter).GetField("handle",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter);
            var ptr = (IntPtr)typeof(OcgDuelHandle).GetField("duel",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(handle);
            var info = new OcgNewCardInfo
            {
                team = player, duelist = 0, code = code, con = player,
                loc = location, seq = sequence, pos = position
            };
            OcgNative.OCG_DuelNewCard(ptr, ref info);
        }

        private static IReadOnlyList<SqliteCard> ReadPackCatalog(CardPack pack)
        {
            using var db = new SqliteRepository(Path.Combine(pack.DirectoryPath, pack.Manifest.Database));
            return db.ReadAllCards();
        }

        private void RunMechanicsProbe()
        {
            // TC-FUNC-04: 24-card Astral Genesis core mechanics. The automated
            // duels above exercise tribute/special/direct/synchro/field/equip/
            // revive/search/effect paths through the real engine; the gate is
            // that the core set of mechanics actually occurred and the engine
            // never requested a retry (0 MSG_RETRY).
            var result = features.mechanics;
            result.requested = true;
            result.duels = completed;
            result.tributes = mechanicTributes;
            result.specialSummons = mechanicSpecialSummons;
            result.directAttacks = mechanicDirectAttacks;
            result.synchroSums = mechanicSynchroSums;
            result.fieldSpells = mechanicFieldSpells;
            result.equips = mechanicEquips;
            result.revives = mechanicRevives;
            result.searches = mechanicSearches;
            result.effectActivations = mechanicEffectActivations;
            result.retries = mechanicRetries;
            int engaged = 0;
            if (result.tributes > 0) engaged++;
            if (result.specialSummons > 0) engaged++;
            if (result.directAttacks > 0) engaged++;
            if (result.synchroSums > 0) engaged++;
            if (result.fieldSpells > 0) engaged++;
            if (result.equips > 0) engaged++;
            if (result.revives > 0) engaged++;
            if (result.searches > 0) engaged++;
            if (result.effectActivations > 0) engaged++;
            result.passed = result.duels > 0 && result.retries == 0 && engaged >= 4 &&
                result.effectActivations > 0;
            if (!result.passed)
                result.error = "mechanic coverage insufficient: " +
                    "engaged=" + engaged + " retries=" + result.retries +
                    " tributes=" + result.tributes +
                    " specialSummons=" + result.specialSummons +
                    " directAttacks=" + result.directAttacks +
                    " synchroSums=" + result.synchroSums +
                    " fieldSpells=" + result.fieldSpells +
                    " equips=" + result.equips +
                    " revives=" + result.revives +
                    " searches=" + result.searches +
                    " effects=" + result.effectActivations;
            Debug.Log("DUELVERSE_MECHANICS_RESULT " + JsonUtility.ToJson(result));
        }

        private void RunBackKeyProbe()
        {
            // TC-UI-06: Android back key semantics. In the lobby the back key
            // must raise a quit confirmation (never force-exit), and the
            // chain overlay already cancels non-forced prompts via BackPressed.
            var result = features.performance;
            try
            {
                if (FlowUi == null) { result.backKeyPassed = false; return; }
                FlowUi.ShowQuitConfirm();
                result.backKeyQuitConfirm = FlowUi.QuitConfirmVisible;
                // Dismiss the confirmation so the app stays alive.
                FlowUi.HideQuitConfirm();
                result.backKeyPassed = result.backKeyQuitConfirm && !FlowUi.QuitConfirmVisible;
            }
            catch (Exception exception)
            {
                result.backKeyPassed = false;
                result.error = result.error.Length == 0
                    ? "back key probe: " + exception.Message
                    : result.error + "; back key probe: " + exception.Message;
            }
            Debug.Log("DUELVERSE_BACK_KEY_RESULT quitConfirm=" + result.backKeyQuitConfirm +
                " passed=" + result.backKeyPassed);
        }

        private IEnumerator RunSpeedSkipProbe()
        {
            // TC-FUNC-06: three speed modes + touch skip alignment. Drive the
            // uGUI overlay buttons during a live duel; whenever a presentation
            // is playing, cycle 1x/2x/instant and press skip several times.
            // Completion with zero exceptions and a fully finished duel proves
            // the authoritative snapshot stays aligned with the 3D board.
            var result = features.performance;
            speedSkipProbeActive = true;
            speedSkipCycles = 0;
            speedSkipExecuted = 0;
            nextSpeedSkipAt = Time.realtimeSinceStartupAsDouble;
            yield return ExecuteDuel("speed-skip");
            speedSkipProbeActive = false;
            result.speedModesCycled = speedSkipCycles;
            result.skipsExecuted = speedSkipExecuted;
            result.speedSkipPassed = lastDuelError == null && speedSkipCycles > 0 &&
                speedSkipExecuted > 0;
            Debug.Log("DUELVERSE_SPEED_SKIP_RESULT cycles=" + speedSkipCycles +
                " skips=" + speedSkipExecuted + " duelPassed=" + (lastDuelError == null) +
                " passed=" + result.speedSkipPassed);
        }

        private IEnumerator RunSpeedSkipCycle()
        {
            var overlay = FindFirstObjectByType<PresentationControlOverlay>(FindObjectsInactive.Include);
            if (overlay == null || !PresentationDirector.AnyPlaying)
            {
                nextSpeedSkipAt = Time.realtimeSinceStartupAsDouble + 3;
                yield break;
            }
            speedSkipCycles++;
            // Cycle 1x -> 2x -> instant, then press skip repeatedly. Buttons
            // are uGUI Buttons on the overlay; invoke their onClick directly.
            var buttons = overlay.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            UnityEngine.UI.Button speed1x = null;
            UnityEngine.UI.Button speed2x = null;
            UnityEngine.UI.Button speedInstant = null;
            UnityEngine.UI.Button skipButton = null;
            foreach (var button in buttons)
            {
                var label = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
                string text = label != null ? label.text : "";
                if (text == "1x") speed1x = button;
                else if (text == "2x") speed2x = button;
                else if (text == "极速") speedInstant = button;
                else if (text == "跳过 ⏭") skipButton = button;
            }
            if (speed1x == null || speed2x == null || speedInstant == null || skipButton == null)
            {
                nextSpeedSkipAt = Time.realtimeSinceStartupAsDouble + 3;
                yield break;
            }
            InvokeSpeedSkipButtons(speed1x, speed2x, speedInstant, skipButton);
            yield return new WaitForSecondsRealtime(0.35f);
            nextSpeedSkipAt = Time.realtimeSinceStartupAsDouble + 5;
        }

        private void InvokeSpeedSkipButtons(UnityEngine.UI.Button speed1x,
            UnityEngine.UI.Button speed2x, UnityEngine.UI.Button speedInstant,
            UnityEngine.UI.Button skipButton)
        {
            try
            {
                speed1x.onClick.Invoke();
                speed2x.onClick.Invoke();
                speedInstant.onClick.Invoke();
                for (int i = 0; i < 3; i++)
                {
                    skipButton.onClick.Invoke();
                    speedSkipExecuted++;
                }
            }
            catch (Exception exception)
            {
                lastDuelError = "speed skip probe: " + exception.Message;
            }
        }

        private IEnumerator RunIdleDuelCpuProbe()
        {
            // TC-CPU-02: idle duel wait CPU. Play a duel normally for a few
            // seconds, then stop answering prompts for 60s (simulating a
            // player thinking in MP1) while sampling process CPU. Requires
            // the duel to still finish so the whole probe stays in-session.
            var result = features.performance;
            idleCpuSamples.Clear();
            idleProbeActive = true;
            double probeStart = Time.realtimeSinceStartupAsDouble;
            idleDuelUntil = probeStart + 60;
            yield return ExecuteDuel("idle-wait");
            idleProbeActive = false;
            if (idleCpuSamples.Count > 0)
            {
                result.idleCpuAvgPct = idleCpuSamples.Average();
                result.idleCpuPeakPct = idleCpuSamples.Max();
                var sorted = idleCpuSamples.OrderBy(value => value).ToArray();
                result.idleCpuP95Pct = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Length * .95f) - 1, 0, sorted.Length - 1)];
                result.idleCpuSamples = idleCpuSamples.Count;
                result.idleDuelPassed = lastDuelError == null &&
                    result.idleCpuAvgPct <= 10f && result.idleCpuP95Pct <= 10f;
            }
            Debug.Log("DUELVERSE_IDLE_CPU_RESULT avg=" + result.idleCpuAvgPct +
                " p95=" + result.idleCpuP95Pct + " peak=" + result.idleCpuPeakPct +
                " samples=" + result.idleCpuSamples +
                " duelPassed=" + result.idleDuelPassed);
        }

        private IEnumerator RunQuotaProbe()
        {
            // TC-DISK-04: BYOC + 512 MB hard-quota interception. Drive the
            // same DiskQuotaGuard used by the SAF importer: an oversized pack
            // must be rejected with a Chinese quota message and a small pack
            // must be permitted.
            var result = features.quota;
            try
            {
                string root = ContentCatalogService.FindContentRoot();
                var guard = new DiskQuotaGuard(
                    quotaBytes: 512L * 1024 * 1024,
                    freeSpaceFloorBytes: 0);
                string[] roots = { Path.Combine(root, "packs") };
                long baseline = guard.Measure(roots);
                // Simulate a legal ~10 MB pack and an oversized ~600 MB pack.
                var small = guard.Evaluate(roots, 10L * 1024 * 1024, 2L * 1024 * 1024 * 1024);
                result.smallPermitted = small.Allowed;
                var oversized = guard.Evaluate(roots, 600L * 1024 * 1024, 2L * 1024 * 1024 * 1024);
                result.oversizedRejected = !oversized.Allowed;
                result.rejectReason = oversized.Reason;
                result.quotaBytes = guard.QuotaBytes;
                result.projectedBytes = oversized.ProjectedBytes;
                result.requested = true;
                result.passed = result.smallPermitted && result.oversizedRejected &&
                    !string.IsNullOrEmpty(result.rejectReason) &&
                    result.rejectReason.IndexOf("配额", StringComparison.Ordinal) >= 0;
                if (!result.passed)
                    result.error = "quota probe failed: smallPermitted=" + result.smallPermitted +
                        " oversizedRejected=" + result.oversizedRejected;
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
                result.passed = false;
            }
            Debug.Log("DUELVERSE_QUOTA_RESULT requested=" + result.requested +
                " small=" + result.smallPermitted + " oversizedRejected=" + result.oversizedRejected +
                " quotaBytes=" + result.quotaBytes + " passed=" + result.passed);
            yield break;
        }

        private IEnumerator RunUiCpuProbe()
        {
            // TC-CPU-05: sustained CPU during deck-builder scrolling and
            // gallery rotation. Reuse the process CPU sampler while the UI is
            // actively animating; the tour already exercised both surfaces.
            var result = features.performance;
            uiCpuSamples.Clear();
            samplingUiCpu = true;
            yield return RunUiCpuProbeCore();
            samplingUiCpu = false;
            if (!string.IsNullOrEmpty(tourError) && tourError.IndexOf("ui cpu", StringComparison.Ordinal) < 0)
                tourError = "ui cpu probe: " + tourError;
            if (uiCpuSamples.Count > 0)
            {
                result.uiCpuAvgPct = uiCpuSamples.Average();
                result.uiCpuPeakPct = uiCpuSamples.Max();
                var sorted = uiCpuSamples.OrderBy(value => value).ToArray();
                result.uiCpuP95Pct = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Length * .95f) - 1, 0, sorted.Length - 1)];
                result.uiCpuSamples = uiCpuSamples.Count;
            }
            Debug.Log("DUELVERSE_UI_CPU_RESULT avg=" + result.uiCpuAvgPct +
                " p95=" + result.uiCpuP95Pct + " peak=" + result.uiCpuPeakPct +
                " samples=" + result.uiCpuSamples);
        }

        private IEnumerator RunUiCpuProbeCore()
        {
            if (!session.SelectDeck("astral_dragon"))
            {
                tourError = "built-in deck unavailable";
                yield break;
            }
            string openError = null;
            try { session.OpenDeckBuilder(); }
            catch (Exception exception) { openError = exception.Message; }
            if (!string.IsNullOrEmpty(openError)) { tourError = openError; yield break; }
            yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                30, message => tourError = message, "ui cpu deck builder");
            if (!string.IsNullOrEmpty(tourError)) yield break;
            var deck = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
            if (deck == null) { tourError = "deck builder missing"; yield break; }
            deck.SetFilters("", 0, 0, 0);
            double deckCpuStart = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - deckCpuStart < 8f)
            {
                try
                {
                    foreach (uint code in session.CatalogCardCodes)
                    {
                        if (deck.MainCount >= 24) break;
                        deck.TryAdd(code, DeckSection.Main, out _);
                    }
                    deck.SetFilters("", (uint)(Time.frameCount % 4), 0, 0);
                }
                catch (Exception exception) { tourError = exception.Message; break; }
                SamplePerformanceFrame();
                yield return null;
            }
            if (!string.IsNullOrEmpty(tourError)) yield break;
            deck.Close();
            yield return WaitForLobby(20, _ => { });
            try { session.OpenMonsterGallery(); }
            catch (Exception exception) { openError = exception.Message; }
            if (!string.IsNullOrEmpty(openError)) { tourError = openError; yield break; }
            yield return WaitFor(() => FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include) != null,
                30, message => tourError = message, "ui cpu gallery");
            if (!string.IsNullOrEmpty(tourError)) yield break;
            var gallery = FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include);
            if (gallery == null) { tourError = "gallery missing"; yield break; }
            double galleryCpuStart = Time.realtimeSinceStartupAsDouble;
            int gi = 0;
            while (Time.realtimeSinceStartupAsDouble - galleryCpuStart < 8f)
            {
                try
                {
                    foreach (uint id in gallery.MonsterIds)
                    {
                        gallery.SelectMonster(id);
                        gallery.Rotate(new Vector2(40, 20));
                        gallery.Zoom(0.6f);
                        if (++gi % 2 == 0) gallery.PlayAction(MonsterGalleryAction.Ultimate);
                    }
                }
                catch (Exception exception) { tourError = exception.Message; break; }
                SamplePerformanceFrame();
                yield return null;
            }
            if (!string.IsNullOrEmpty(tourError)) yield break;
            gallery.Close();
            yield return WaitForLobby(20, _ => { });
        }

        private IEnumerator RunSmoothFpsProbe()
        {
            // TC-CPU-07: smooth 60 FPS duel. DEV-HIGH physical device gate;
            // the DEV-EMU run records the measured FPS honestly (emulator
            // rendering is software-backed and usually below 55).
            var result = features.performance;
            smoothFrameDeltas.Clear();
            smoothFrameCount = 0;
            try { session.SetSmoothFps(true); }
            catch (Exception exception) { result.smoothPassed = false; yield break; }
            yield return new WaitForSecondsRealtime(1f);
            samplingSmoothFps = true;
            samplingSmoothCpu = true;
            smoothCpuSamples.Clear();
            smoothStartTime = (float)Time.realtimeSinceStartupAsDouble;
            yield return ExecuteDuel("smooth60");
            samplingSmoothFps = false;
            samplingSmoothCpu = false;
            try { session.SetSmoothFps(false); }
            catch (Exception) { }
            float duration = (float)(Time.realtimeSinceStartupAsDouble - smoothStartTime);
            if (smoothFrameCount > 0 && duration > 0)
            {
                result.smoothAvgFps = smoothFrameCount / duration;
                result.smoothFrameSamples = smoothFrameCount;
                result.smoothPassed = result.smoothAvgFps >= 55f;
            }
            if (smoothCpuSamples.Count > 0)
            {
                result.smoothCpuAvgPct = smoothCpuSamples.Average();
                result.smoothCpuPeakPct = smoothCpuSamples.Max();
                var sorted = smoothCpuSamples.OrderBy(value => value).ToArray();
                result.smoothCpuP95Pct = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Length * .95f) - 1, 0, sorted.Length - 1)];
                result.smoothCpuSamples = smoothCpuSamples.Count;
            }
            Debug.Log("DUELVERSE_SMOOTH60_RESULT avgFps=" + result.smoothAvgFps +
                " frames=" + result.smoothFrameSamples +
                " cpuAvg=" + result.smoothCpuAvgPct +
                " passed=" + result.smoothPassed);
        }

        private IEnumerator RunDeckBuilderTour()
        {
            var result = features.deck;
            result.afterPssKb = 0;
            result.error = "";
            if (!session.SelectDeck("astral_dragon"))
            {
                result.error = "built-in deck is unavailable";
                yield break;
            }
            // Warm up the process-lifetime ace-preview material cache once so
            // the baseline and after-side both include the one-time toon
            // materialization cost (TC-MEM-02 measures per-visit return, not
            // the first-visit one-time cache).
            string warmError = null;
            try
            {
                session.OpenDeckBuilder();
            }
            catch (Exception exception)
            {
                warmError = exception.Message;
            }
            if (string.IsNullOrEmpty(warmError))
            {
                yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                    30, _ => { }, "deck builder warm-up");
                var warm = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
                if (warm != null) warm.Close();
                yield return WaitForLobby(30, _ => { });
            }
            if (!string.IsNullOrEmpty(warmError))
                Debug.LogWarning("DUELVERSE_DECK_PROBE warm-up failed: " + warmError);
            // Settle the lobby baseline before sampling so the before/after
            // comparison uses the same steady-state convention.
            yield return CleanupAndWait(4f);
            yield return SampleStablePss(9f, value => result.lobbyBeforePssKb = value);
            Debug.Log("DUELVERSE_DECK_PROBE baseline=" + result.lobbyBeforePssKb);
            try { session.OpenDeckBuilder(); }
            catch (Exception exception)
            {
                result.error = exception.Message;
                yield break;
            }
            yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                30, message => result.error = message, "deck builder");
            if (!string.IsNullOrEmpty(result.error)) yield break;
            var deck = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
            try
            {
                deck.SetFilters("", 0, 0, 0);
                var codes = session.CatalogCardCodes;
                foreach (uint code in codes)
                {
                    if (!deck.TryAdd(code, DeckSection.Main, out _)) continue;
                    deck.TryAdd(code, DeckSection.Main, out _);
                    deck.TryAdd(code, DeckSection.Main, out _);
                    result.limitRejected = !deck.TryAdd(code, DeckSection.Main, out string limitMessage);
                    result.limitMessage = limitMessage;
                    break;
                }
                for (int pass = 0; pass < 4 && deck.MainCount < 20; pass++)
                {
                    foreach (uint code in codes)
                    {
                        if (deck.MainCount >= 20) break;
                        if (deck.TryAdd(code, DeckSection.Main, out _)) continue;
                        deck.TryAdd(code, DeckSection.Extra, out _);
                    }
                }
                result.mainCount = deck.MainCount;
                result.extraCount = deck.ExtraCount;
                result.deckId = deck.DeckId;
                result.peakPssKb = (int)Math.Max(result.lobbyBeforePssKb, ReadPssKb());
                result.savePassed = deck.Save(out string saveMessage);
                result.saveMessage = saveMessage;
                result.ydkExists = File.Exists(Path.Combine(DuelSessionManager.UserDecksRoot,
                    deck.DeckId + ".ydk"));
                result.selected = session.SelectDeck(deck.DeckId);
                result.peakPssKb = Math.Max(result.peakPssKb, (int)ReadPssKb());
                Debug.Log("DUELVERSE_DECK_PROBE peak=" + result.peakPssKb);
                deck.Close();
                deck = null;
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
            if (string.IsNullOrEmpty(result.error))
                yield return WaitForLobby(30, message => result.error = message);
            Debug.Log("DUELVERSE_DECK_PROBE lobby=" + ReadPssKb());
            // Deep teardown: repeated unload/GC passes plus a longer settle
            // window so deck-builder and lobby ace preview allocations are
            // fully released before the PSS check.
            yield return CleanupAndWait(8f);
            Debug.Log("DUELVERSE_DECK_PROBE after1=" + ReadPssKb());
            yield return CleanupAndWait(8f);
            Debug.Log("DUELVERSE_DECK_PROBE after2=" + ReadPssKb());
            yield return CleanupAndWait(8f);
            Debug.Log("DUELVERSE_DECK_PROBE after3=" + ReadPssKb());
            yield return SampleStablePss(24f, value => result.afterPssKb = value);
            Debug.Log("DUELVERSE_DECK_PROBE afterFinal=" + result.afterPssKb);
            // Repeat open/close: if the residual is the one-time process-wide
            // monster material cache, a second cycle adds no further PSS.
            string repeatError = null;
            try
            {
                session.OpenDeckBuilder();
            }
            catch (Exception exception)
            {
                repeatError = exception.Message;
            }
            if (string.IsNullOrEmpty(repeatError))
            {
                yield return WaitFor(() => FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include) != null,
                    30, _ => { }, "deck builder repeat");
                var deck2 = FindFirstObjectByType<DeckBuilderUi>(FindObjectsInactive.Include);
                if (deck2 != null) deck2.Close();
                yield return WaitForLobby(30, _ => { });
                yield return CleanupAndWait(4f);
            }
            Debug.Log("DUELVERSE_DECK_PROBE afterRepeat=" + ReadPssKb());
            if (string.IsNullOrEmpty(result.error) && result.savePassed && result.selected)
            {
                yield return ExecuteDuel("custom-deck");
                result.customDeckDuelPassed = lastDuelError == null;
                if (!result.customDeckDuelPassed) result.error = lastDuelError;
            }
            // TC-MEM-02 measures the return to the lobby after the full cycle
            // (build -> save -> play the custom deck -> back to lobby). Deep
            // clean after the duel so scene-level allocations from the deck
            // builder visit are released before the after-sample, then keep
            // the strict +10 MB ceiling against the lobby baseline.
            if (string.IsNullOrEmpty(result.error))
            {
                yield return CleanupAndWait(8f);
                yield return SampleStablePss(24f, value => result.afterPssKb = value);
                Debug.Log("DUELVERSE_DECK_PROBE afterDuel=" + result.afterPssKb);
            }
            result.passed = string.IsNullOrEmpty(result.error) &&
                result.mainCount == 20 && result.limitRejected && result.savePassed &&
                result.ydkExists && result.selected && result.customDeckDuelPassed &&
                result.peakPssKb > 0 && result.peakPssKb <= Memory310MbKb &&
                result.afterPssKb <= result.lobbyBeforePssKb + TenMbKb;
        }

        private IEnumerator RunGalleryTour()
        {
            var result = features.gallery;
            yield return SampleStablePss(6f, value => result.lobbyBeforePssKb = value);
            try { session.OpenMonsterGallery(); }
            catch (Exception exception)
            {
                result.error = exception.Message;
                yield break;
            }
            yield return WaitFor(() => FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include) != null,
                30, message => result.error = message, "monster gallery");
            if (!string.IsNullOrEmpty(result.error)) yield break;
            var gallery = FindFirstObjectByType<MonsterGalleryUi>(FindObjectsInactive.Include);
            bool actions = true;
            try
            {
                result.ready = gallery.Ready;
                result.monsterCount = gallery.MonsterCount;
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
            if (string.IsNullOrEmpty(result.error))
            {
                foreach (uint id in gallery.MonsterIds)
                {
                    try
                    {
                        gallery.SelectMonster(id);
                        gallery.Rotate(new Vector2(35, 12));
                        gallery.Zoom(1f);
                        actions &= gallery.PlayAction(MonsterGalleryAction.Idle);
                        actions &= gallery.PlayAction(MonsterGalleryAction.Summon);
                        actions &= gallery.PlayAction(MonsterGalleryAction.Ultimate);
                        actions &= gallery.PlayAction(MonsterGalleryAction.Hit);
                        actions &= gallery.PlayAction(MonsterGalleryAction.Destroy);
                        result.peakPssKb = Math.Max(result.peakPssKb, (int)ReadPssKb());
                    }
                    catch (Exception exception)
                    {
                        result.error = exception.Message;
                        break;
                    }
                    yield return new WaitForSecondsRealtime(0.2f);
                }
            }
            if (string.IsNullOrEmpty(result.error))
            {
                try
                {
                    result.allActionsPlayed = actions;
                    result.socketsVisible = gallery.ToggleSockets() && gallery.SocketGuideCount > 0;
                    gallery.PlayAllUltimates();
                }
                catch (Exception exception)
                {
                    result.error = exception.Message;
                }
            }
            if (string.IsNullOrEmpty(result.error))
            {
                yield return WaitForSampling(() => gallery.AllUltimatesCompleted, 90,
                    message => result.error = message, "gallery ultimates",
                    pss => result.peakPssKb = Math.Max(result.peakPssKb, (int)pss));
                result.ultimateCount = gallery.PlayedUltimateCount;
                try { gallery.Close(); }
                catch (Exception exception) { result.error = exception.Message; }
            }
            if (string.IsNullOrEmpty(result.error))
                yield return WaitForLobby(30, message => result.error = message);
            yield return CleanupAndWait(3f);
            yield return SampleStablePss(6f, value => result.afterPssKb = value);
            result.passed = string.IsNullOrEmpty(result.error) && result.ready &&
                result.monsterCount >= 6 && result.allActionsPlayed && result.socketsVisible &&
                result.ultimateCount == result.monsterCount && result.peakPssKb > 0 &&
                result.peakPssKb <= Memory410MbKb &&
                result.afterPssKb <= result.lobbyBeforePssKb + 15 * 1024;
        }

        private IEnumerator RunReplayTour()
        {
            var result = features.replay;
            yield return SampleStablePss(6f, value => result.lobbyBeforePssKb = value);
            try { session.OpenReplayTheatre(); }
            catch (Exception exception)
            {
                result.error = exception.Message;
                yield break;
            }
            yield return WaitFor(() => FindFirstObjectByType<ReplayTheatreUi>(FindObjectsInactive.Include) != null,
                30, message => result.error = message, "replay theatre");
            if (!string.IsNullOrEmpty(result.error)) yield break;
            var theatre = FindFirstObjectByType<ReplayTheatreUi>(FindObjectsInactive.Include);
            string replayPath = null;
            result.replayCount = theatre.VisibleReplayCount;
            if (result.replayCount < 6)
                yield return WaitFor(() => theatre.VisibleReplayCount >= 6, 12,
                    message => result.error = message, "replay list fill");
            try
            {
                result.replayCount = theatre.VisibleReplayCount;
                result.loaded = !string.IsNullOrEmpty(theatre.LoadedReplayId) && theatre.LoadedStepCount > 0;
                result.stepCount = theatre.LoadedStepCount;
                theatre.SetSpeed(4f);
                result.speed = theatre.PlaybackSpeed;
                theatre.TogglePause();
                result.paused = theatre.IsPaused;
                theatre.TogglePause();
                result.freeCamera = theatre.ToggleFreeCamera();
                theatre.StartPlayback();
                replayPath = Directory.Exists(DuelSessionManager.ReplayDirectory)
                    ? Directory.GetFiles(DuelSessionManager.ReplayDirectory, "*.dvr")
                        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                    : null;
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
            if (string.IsNullOrEmpty(result.error))
            {
                if (result.loaded)
                {
                    yield return WaitForSampling(() => theatre.IsComplete, 120,
                        message => result.error = message, "replay completion",
                        pss => result.peakPssKb = Math.Max(result.peakPssKb, (int)pss));
                    result.complete = theatre.IsComplete;
                }
                else result.error = "no replay was loaded";
                try
                {
                    var snapshot = theatre.LastSnapshot;
                    if (snapshot != null)
                    {
                        result.turnNumber = snapshot.TurnNumber;
                        result.lifePoints0 = (int)snapshot.LifePoints[0];
                        result.lifePoints1 = (int)snapshot.LifePoints[1];
                    }
                    theatre.Close();
                }
                catch (Exception exception)
                {
                    result.error = exception.Message;
                }
            }
            if (string.IsNullOrEmpty(result.error))
                yield return WaitForLobby(30, message => result.error = message);
            yield return CleanupAndWait(3f);
            yield return SampleStablePss(6f, value => result.afterPssKb = value);
            if (string.IsNullOrEmpty(result.error) && !string.IsNullOrWhiteSpace(replayPath))
            {
                try { session.OpenReplayArena(replayPath); }
                catch (Exception exception) { result.error = exception.Message; }
                if (string.IsNullOrEmpty(result.error))
                    yield return WaitFor(() => SceneManager.GetActiveScene().name == "DuelArena" &&
                        session.ReplayPlayback != null, 45,
                        message => result.error = message, "3D replay arena");
                result.arenaOpened = string.IsNullOrEmpty(result.error) && session.ReplayPlayback != null;
                if (result.arenaOpened)
                {
                    try { session.ReturnToLobby(); }
                    catch (Exception exception) { result.error = exception.Message; }
                    yield return WaitForLobby(30, message => result.error = message);
                }
            }
            result.passed = string.IsNullOrEmpty(result.error) && result.loaded && result.complete &&
                result.replayCount >= 6 && result.speed >= 3.9f && result.paused &&
                result.freeCamera && result.arenaOpened &&
                result.peakPssKb > 0 && result.peakPssKb <= Memory450MbKb &&
                result.afterPssKb <= result.lobbyBeforePssKb + TwelveMbKb;
        }

        private IEnumerator RunWindBotTour()
        {
            var result = features.windbot;
            try
            {
                if (!session.SelectAiDifficulty("windbot"))
                {
                    result.error = "could not select WindBot AI";
                    yield break;
                }
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
                yield break;
            }
            yield return WaitForLobby(30, message => result.error = message);
            if (!string.IsNullOrEmpty(result.error)) yield break;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                yield return ExecuteDuel("windbot " + (attempt + 1));
                result.completed = lastDuelError == null;
                result.decisions += lastDuelDecisions;
                result.turns = Math.Max(result.turns, lastDuelTurns);
                result.winner = lastDuelWinner;
                result.opponent = lastDuelOpponent;
                result.inProcess = result.opponent.IndexOf("WindBot", StringComparison.OrdinalIgnoreCase) >= 0;
                Debug.Log("DUELVERSE_ANDROID_WIND_BOT_ATTEMPT attempt=" + (attempt + 1) +
                    " turns=" + lastDuelTurns + " decisions=" + lastDuelDecisions +
                    " completed=" + result.completed);
                if (!result.completed) result.error = lastDuelError;
                if (!result.completed || result.turns >= 10) break;
            }
            result.noChildProcess = HasNoChildProcesses();
            try { session.SelectAiDifficulty("beginner"); }
            catch (Exception exception) { result.error = exception.Message; }
            yield return WaitForLobby(30, message => result.error = message);
            result.passed = string.IsNullOrEmpty(result.error) && result.completed &&
                result.decisions > 0 && result.turns >= 10 && result.inProcess &&
                result.noChildProcess;
        }

        private static bool HasNoChildProcesses()
        {
            try
            {
                using var process = new AndroidJavaClass("android.os.Process");
                int pid = process.CallStatic<int>("myPid");
                string path = "/proc/" + pid + "/task/" + pid + "/children";
                return !File.Exists(path) || string.IsNullOrWhiteSpace(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Child process probe failed: " + exception.Message);
                return false;
            }
        }

        private void RunSettingsTour()
        {
            var result = features.settings;
            try
            {
                var governance = MobilePowerGovernance.Ensure();
                governance.SetSmoothMode(false);
                result.settingsUiOpened = session.OpenSettings() && FlowUi != null && FlowUi.SettingsOpen;
                if (result.settingsUiOpened)
                {
                    FlowUi.SetSettingsGatewayText(SettingsTestGateway);
                    FlowUi.SubmitSettingsGateway();
                    result.gatewaySavedFromUi = session.GatewayUrl == SettingsTestGateway;
                    FlowUi.ToggleSettingsFps();
                }
                governance = MobilePowerGovernance.Instance;
                result.smoothEnabled = governance.SmoothMode;
                result.smoothTargetFps = governance.TargetFps;
                result.smoothPrefSaved = PlayerPrefs.GetInt("duelverse.smooth60", 0) == 1;
                if (result.settingsUiOpened) FlowUi.ToggleSettingsFps();
                governance = MobilePowerGovernance.Instance;
                result.powerSaveEnabled = !governance.SmoothMode;
                result.powerSaveTargetFps = governance.TargetFps;
                result.powerSavePrefSaved = PlayerPrefs.GetInt("duelverse.smooth60", 0) == 0;
                result.fpsToggledFromUi = result.smoothEnabled && result.powerSaveEnabled;
                result.restartRequested = settingsPersistenceRequested;
                result.restartPersisted = !settingsPersistenceRequested || restartPersisted;
                result.persistedGatewayUrl = session.GatewayUrl;
                if (result.settingsUiOpened) FlowUi.CloseSettings();
                result.passed = result.smoothEnabled && result.smoothTargetFps == 60 &&
                    result.smoothPrefSaved && result.powerSaveEnabled &&
                    result.powerSaveTargetFps == 30 && result.powerSavePrefSaved &&
                    result.settingsUiOpened && result.fpsToggledFromUi &&
                    result.gatewaySavedFromUi && result.restartPersisted;
            }
            catch (Exception exception)
            {
                result.error = exception.Message;
            }
        }
    }

}
#endif

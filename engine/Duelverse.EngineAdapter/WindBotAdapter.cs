#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    /// <summary>
    /// Drives the pinned WindBot-Ignite policy in a persistent local process. The
    /// transport carries detached authoritative snapshots and prompt DTOs only.
    /// </summary>
    public sealed class WindBotAdapter : IDuelBot, IDisposable
    {
        private readonly Process process;
        private readonly StreamWriter input;
        private readonly StreamReader output;
        private readonly Action<string>? diagnostic;
        private bool disposed;

        public string BotName => "WindBot-Ignite";
        public bool IsRunning => !disposed && process != null && !process.HasExited;

        public WindBotAdapter(string dotnetPath, string workerPath, string cardDatabase, string? workingDirectory = null, Action<string>? diagnostic = null)
        {
            if (string.IsNullOrWhiteSpace(workerPath)) throw new ArgumentException("A WindBot worker path is required.", nameof(workerPath));
            if (!File.Exists(workerPath)) throw new FileNotFoundException("WindBot worker was not built.", workerPath);
            if (!File.Exists(cardDatabase)) throw new FileNotFoundException("WindBot card database is missing.", cardDatabase);
            this.diagnostic = diagnostic;
            var start = new ProcessStartInfo
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Path.GetDirectoryName(workerPath)! : workingDirectory
            };
            if (string.IsNullOrWhiteSpace(dotnetPath))
            {
                start.FileName = workerPath;
            }
            else
            {
                start.FileName = dotnetPath;
                start.ArgumentList.Add(workerPath);
            }
            start.ArgumentList.Add(cardDatabase);
            try
            {
                process = Process.Start(start) ?? throw new InvalidOperationException("WindBot process did not start.");
                input = process.StandardInput;
                output = process.StandardOutput;
                input.AutoFlush = true;
                string? ready = output.ReadLineAsync().GetAwaiter().GetResult();
                if (ready != "READY\tWindBot-Ignite\t1")
                {
                    string error = process.StandardError.ReadToEnd();
                    throw new InvalidOperationException("WindBot worker handshake failed. " + (ready ?? error));
                }
                process.ErrorDataReceived += (_, args) => { if (!string.IsNullOrWhiteSpace(args.Data)) diagnostic?.Invoke(args.Data!); };
                process.BeginErrorReadLine();
            }
            catch
            {
                if (process != null && !process.HasExited) process.Kill();
                process?.Dispose();
                throw;
            }
        }

        public DuelResponseDto Decide(DuelPrompt prompt, AuthoritativeDuelState state)
        {
            if (disposed) throw new ObjectDisposedException(nameof(WindBotAdapter));
            if (prompt == null) throw new ArgumentNullException(nameof(prompt));
            if (state == null) throw new ArgumentNullException(nameof(state));
            string payload = WindBotWire.Write(prompt, state);
            input.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)));
            input.Flush();
            while (true)
            {
                string? response = output.ReadLine();
                if (response == null) throw new InvalidOperationException("WindBot process exited before returning a decision.");
                if (response.StartsWith("ERR\t", StringComparison.Ordinal))
                    throw new InvalidOperationException("WindBot: " + response.Substring(4));
                if (response == "OK\tINT\t-1") return DuelResponseDto.Integer(-1);
                if (response.StartsWith("OK\tINT\t", StringComparison.Ordinal))
                    return DuelResponseDto.Integer(int.Parse(response.Substring(7), CultureInfo.InvariantCulture));
                if (response.StartsWith("OK\tSELECT\t", StringComparison.Ordinal))
                {
                    string values = response.Substring(10);
                    uint[] indices = string.IsNullOrEmpty(values)
                        ? Array.Empty<uint>()
                        : values.Split(',').Select(value => uint.Parse(value, CultureInfo.InvariantCulture)).ToArray();
                    return DuelResponseDto.SelectCards(indices);
                }
                if (response.StartsWith("OK\tPLACE\t", StringComparison.Ordinal))
                {
                    string values = response.Substring(9);
                    if (string.IsNullOrEmpty(values)) throw new InvalidDataException("WindBot returned no places.");
                    return DuelResponseDto.Places(values.Split(',').Select(ParsePlace).ToArray());
                }
                throw new InvalidDataException("Unknown WindBot response: " + response);
            }
        }

        private static PlaceSelection ParsePlace(string value)
        {
            var fields = value.Split(':');
            if (fields.Length != 3) throw new InvalidDataException("Invalid WindBot place.");
            return new PlaceSelection(
                byte.Parse(fields[0], CultureInfo.InvariantCulture),
                byte.Parse(fields[1], CultureInfo.InvariantCulture),
                byte.Parse(fields[2], CultureInfo.InvariantCulture));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { input.Close(); } catch { }
            try { if (!process.WaitForExit(1000)) process.Kill(); } catch { }
            process.Dispose();
        }
    }

    internal static class WindBotWire
    {
        public static string Write(DuelPrompt prompt, AuthoritativeDuelState state)
        {
            var text = new StringBuilder();
            Line(text, "STATE", state.LifePoints[0], state.LifePoints[1], state.DeckCounts[0], state.DeckCounts[1], state.TurnNumber, state.Phase, state.TurnPlayer);
            foreach (var card in state.Cards)
                Line(text, "CARD", card.CardCode, card.Controller, card.Location, card.Sequence, card.Position, card.Attack, card.Defense);
            Line(text, "PROMPT", prompt.MessageType);
            switch (prompt)
            {
                case IdleCommandPrompt value: WriteIdle(text, value); break;
                case BattleCommandPrompt value: WriteBattle(text, value); break;
                case EffectYesNoPrompt value:
                    Line(text, "EFFECT_YN", value.Player, value.Code, value.Location.Controller, value.Location.Location, value.Location.Sequence, value.Description);
                    break;
                case YesNoPrompt value:
                    Line(text, "YES_NO", value.Player, value.Description);
                    break;
                case OptionPrompt value:
                    Line(text, "OPTIONS", value.Player, value.Options.Count);
                    foreach (ulong option in value.Options) Line(text, "VALUE", option);
                    break;
                case CardSelectionPrompt value:
                    Line(text, "CARDS", value.Player, Flag(value.Cancelable), value.Min, value.Max);
                    WriteSelections(text, value.Cards.Select(card => new Selection(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)));
                    break;
                case ChainPrompt value:
                    Line(text, "CHAIN", value.Player, Flag(value.Forced), value.Timing, value.Options.Count);
                    foreach (var option in value.Options)
                        Line(text, "OPTION", option.Code, option.Location.Controller, option.Location.Location, option.Location.Sequence, option.Description, option.Mode);
                    break;
                case PlacePrompt value:
                    Line(text, "PLACE", value.Player, value.Count, value.UnavailableMask);
                    break;
                case PositionPrompt value:
                    Line(text, "POSITION", value.Player, value.Code, value.Positions);
                    break;
                case TributePrompt value:
                    Line(text, "TRIBUTE", value.Player, Flag(value.Cancelable), value.Min, value.Max, value.Cards.Count);
                    foreach (var card in value.Cards)
                        Line(text, "TRIBUTE_CARD", card.Card.Code, card.Card.Controller, card.Card.Location, card.Card.Sequence, card.ReleaseValue);
                    break;
                case SelectUnselectPrompt value:
                    Line(text, "SELECT_UNSELECT", value.Player, Flag(value.Finishable), Flag(value.Cancelable), value.Min, value.Max);
                    WriteSelections(text, value.Selectable.Select(card => new Selection(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)));
                    WriteSelections(text, value.Selected.Select(card => new Selection(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)));
                    break;
                case SumSelectionPrompt value:
                    Line(text, "SUM", value.Player, value.Mode, value.Target, value.Min, value.Max, value.Required.Count, value.Choices.Count);
                    foreach (var card in value.Required)
                        Line(text, "REQUIRED_CARD", card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence, card.Value);
                    foreach (var card in value.Choices)
                        Line(text, "CHOICE_CARD", card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence, card.Value);
                    break;
                case RetryPrompt: break;
                default: throw new NotSupportedException($"WindBot cannot transport prompt {prompt.MessageType} ({prompt.GetType().Name}).");
            }
            text.AppendLine("END");
            return text.ToString();
        }

        private static void WriteIdle(StringBuilder text, IdleCommandPrompt value)
        {
            Line(text, "PLAYER", value.Player);
            WriteCards(text, "SUMMON", value.Summon);
            WriteCards(text, "SPECIAL", value.SpecialSummon);
            WriteCards(text, "REPOSITION", value.Reposition);
            WriteCards(text, "MONSTER_SET", value.MonsterSet);
            WriteCards(text, "SPELL_SET", value.SpellSet);
            WriteEffects(text, value.Effects);
            Line(text, "FLAGS", Flag(value.ToBattle), Flag(value.ToEnd), Flag(value.CanShuffle));
        }

        private static void WriteBattle(StringBuilder text, BattleCommandPrompt value)
        {
            Line(text, "PLAYER", value.Player);
            WriteEffects(text, value.Effects);
            Line(text, "ATTACKS", value.Attackers.Count);
            foreach (var attack in value.Attackers)
                Line(text, "ATTACK", attack.Card.Code, attack.Card.Controller, attack.Card.Location, attack.Card.Sequence, Flag(attack.DirectAttackable));
            Line(text, "FLAGS", Flag(value.ToMain2), Flag(value.ToEnd));
        }

        private static void WriteCards(StringBuilder text, string name, IReadOnlyList<PromptCard> cards)
        {
            Line(text, name, cards.Count);
            foreach (var card in cards) Line(text, "PC", card.Code, card.Controller, card.Location, card.Sequence);
        }

        private static void WriteEffects(StringBuilder text, IReadOnlyList<EffectOption> effects)
        {
            Line(text, "EFFECTS", effects.Count);
            foreach (var effect in effects)
                Line(text, "EFFECT", effect.Card.Code, effect.Card.Controller, effect.Card.Location, effect.Card.Sequence, effect.Description);
        }

        private static void WriteSelections(StringBuilder text, IEnumerable<Selection> cards)
        {
            var values = cards.ToArray();
            Line(text, "SELECTION", values.Length);
            foreach (var card in values) Line(text, "SC", card.Code, card.Controller, card.Location, card.Sequence);
        }

        private static void Line(StringBuilder text, string name, params object[] values)
        {
            text.Append(name);
            foreach (var value in values)
            {
                text.Append('\t');
                text.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            text.Append('\n');
        }

        private static int Flag(bool value) => value ? 1 : 0;
        private readonly struct Selection
        {
            public uint Code { get; }
            public byte Controller { get; }
            public byte Location { get; }
            public uint Sequence { get; }
            public Selection(uint code, byte controller, byte location, uint sequence) { Code = code; Controller = controller; Location = location; Sequence = sequence; }
        }
    }
}

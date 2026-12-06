using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Duelverse.Presentation
{
    [Serializable] public sealed class PresentationTrack
    {
        public string type;
        public float start;
        public float duration;
        public string action;
        public string socket;
        public string asset;
    }
    [Serializable] public sealed class PresentationTemplate
    {
        public int schemaVersion;
        public string kind;
        public string id;
        public string eventKind;
        public uint fallbackAttribute;
        public float duration;
        public PresentationTrack[] tracks;
    }
    [Serializable] public sealed class PresentationBinding { public string eventKind; public string templateId; }
    [Serializable] public sealed class CardPresentation
    {
        public int schemaVersion;
        public string kind;
        public uint cardCode;
        public PresentationBinding[] bindings;
    }
    [Serializable] internal sealed class PresentationFileHeader { public int schemaVersion; public string kind; }

    /// <summary>Loads data-only presentation bindings, with card-specific overrides and attribute fallback.</summary>
    public sealed class PresentationResolver
    {
        private readonly Dictionary<string, PresentationTemplate> templates = new Dictionary<string, PresentationTemplate>(StringComparer.Ordinal);
        private readonly Dictionary<uint, CardPresentation> cards = new Dictionary<uint, CardPresentation>();
        private readonly Dictionary<(PresentationEventKind, uint), string> fallbacks = new Dictionary<(PresentationEventKind, uint), string>();

        public static PresentationResolver LoadDirectory(string directory)
            =>LoadDirectories(new[]{directory},false);

        public static PresentationResolver LoadDirectories(IEnumerable<string> directories)
            =>LoadDirectories(directories,true);

        private static PresentationResolver LoadDirectories(IEnumerable<string> directories,bool allowOverrides)
        {
            if(directories==null)throw new ArgumentNullException(nameof(directories));
            var result = new PresentationResolver();
            foreach(string directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A presentation directory is required.", nameof(directory));
                if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
                var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.Ordinal);
                foreach (var file in files) result.LoadFile(file,allowOverrides);
            }
            foreach (var card in result.cards.Values)
                foreach (var binding in card.bindings)
                    if (!result.templates.TryGetValue(binding.templateId, out var template) || template.eventKind != binding.eventKind)
                        throw new InvalidDataException($"Card {card.cardCode} references missing or mismatched template '{binding.templateId}'.");
            return result;
        }

        public PresentationTemplate Resolve(PresentationEvent ev, uint attribute)
        {
            if (ev == null) throw new ArgumentNullException(nameof(ev));
            if (cards.TryGetValue(ev.CardCode, out var card))
                foreach (var binding in card.bindings)
                    if (binding.eventKind == ev.Kind.ToString()) return templates[binding.templateId];
            if (fallbacks.TryGetValue((ev.Kind, attribute), out var id) || fallbacks.TryGetValue((ev.Kind, 0u), out id)) return templates[id];
            // Unsupported attributes use the authored light effect, then dark, rather than skipping validation entirely.
            if (fallbacks.TryGetValue((ev.Kind, 16u), out id) || fallbacks.TryGetValue((ev.Kind, 32u), out id)) return templates[id];
            return null;
        }

        private void LoadFile(string file,bool allowOverrides)
        {
            string text = File.ReadAllText(file);
            var header = JsonUtility.FromJson<PresentationFileHeader>(text);
            if (header == null || header.schemaVersion != 1) throw new InvalidDataException("Unsupported presentation schema: " + file);
            if (header.kind == "template") LoadTemplate(JsonUtility.FromJson<PresentationTemplate>(text), file,allowOverrides);
            else if (header.kind == "card") LoadCard(JsonUtility.FromJson<CardPresentation>(text), file,allowOverrides);
            else throw new InvalidDataException("Unknown presentation kind: " + file);
        }
        private void LoadTemplate(PresentationTemplate template, string file,bool allowOverride)
        {
            if (template == null || string.IsNullOrWhiteSpace(template.id) || !Enum.TryParse(template.eventKind, out PresentationEventKind kind) ||
                !Enum.IsDefined(typeof(PresentationEventKind), kind) || template.duration <= 0 || template.tracks == null || template.tracks.Length == 0)
                throw new InvalidDataException("Invalid template: " + file);
            foreach (var track in template.tracks)
                if (track == null || string.IsNullOrWhiteSpace(track.type) || track.start < 0 || track.duration < 0 || track.start + track.duration > template.duration + .001f)
                    throw new InvalidDataException("Invalid track: " + file);
            if (templates.ContainsKey(template.id) && !allowOverride) throw new InvalidDataException("Duplicate template: " + template.id);
            if(allowOverride)
            {
                var old=new List<(PresentationEventKind,uint)>();foreach(var pair in fallbacks)if(pair.Value==template.id)old.Add(pair.Key);
                foreach(var key in old)fallbacks.Remove(key);
            }
            templates[template.id] = template;
            if (template.fallbackAttribute != 0)
            {
                var key = (kind, template.fallbackAttribute);
                if (fallbacks.ContainsKey(key)) throw new InvalidDataException("Duplicate attribute fallback: " + file);
                fallbacks.Add(key, template.id);
            }
        }
        private void LoadCard(CardPresentation card, string file,bool allowOverride)
        {
            if (card == null || card.cardCode == 0 || card.bindings == null || card.bindings.Length == 0) throw new InvalidDataException("Invalid card binding: " + file);
            var kinds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in card.bindings)
                if (binding == null || !Enum.TryParse(binding.eventKind, out PresentationEventKind kind) || !Enum.IsDefined(typeof(PresentationEventKind), kind) ||
                    string.IsNullOrWhiteSpace(binding.templateId) || !kinds.Add(binding.eventKind)) throw new InvalidDataException("Invalid or duplicate card binding: " + file);
            if (cards.ContainsKey(card.cardCode) && !allowOverride) throw new InvalidDataException("Duplicate card presentation: " + card.cardCode);
            cards[card.cardCode] = card;
        }
    }
}

using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BiowareLocalizationPlugin.LocalizedResources
{
    // [Fork] a mod's own full version of a text file (e.g. a translation), with the single texts of the mods before and after it
    internal class FullVersionTexts
    {
        private ModifiedLocalizationResource m_before;
        private ModifiedLocalizationResource m_after;

        public ResAssetEntry Entry { get; private set; }
        public byte[] Data { get; private set; }

        public FullVersionTexts(ModifiedLocalizationResource before)
        {
            m_before = before;
        }

        // a later full version takes the place of the earlier one
        public void SetFullVersion(ResAssetEntry entry, byte[] data)
        {
            if (m_after != null)
            {
                m_before = Merged(m_before, m_after);
                m_after = null;
            }
            Entry = entry;
            Data = data;
        }

        public void AddEdits(ModifiedLocalizationResource edits)
        {
            m_after = Merged(m_after, edits);
        }

        // null when the full version has the last word on every text
        public LocalizedStringResource Combine(AssetManager am, ResAssetEntry gameEntry)
        {
            // old mods may have no id
            Entry.ResRid = gameEntry.ResRid;

            LocalizedStringResource full = Read(am, null);
            ModifiedLocalizationResource edits = new ModifiedLocalizationResource();
            edits.InitResourceId(Entry.ResRid);

            if (m_before != null)
            {
                // an empty one, so only the game's own texts are read
                LocalizedStringResource game = am.GetResAs<LocalizedStringResource>(gameEntry, new ModifiedLocalizationResource());
                Dictionary<uint, string> gameTexts = Texts(game);
                Dictionary<uint, string> fullTexts = Texts(full);

                foreach (KeyValuePair<uint, string> text in m_before.AlteredTexts)
                {
                    if (!fullTexts.TryGetValue(text.Key, out string fullText) || (gameTexts.TryGetValue(text.Key, out string gameText) && gameText == fullText))
                        edits.SetText(text.Key, text.Value);
                }

                HashSet<uint> fullAdjectives = new HashSet<uint>(full.GetAllDefaultDeclinatedAdjectivesIds());
                foreach (KeyValuePair<uint, List<string>> adjective in m_before.AlteredDeclinatedCraftingAdjectives)
                {
                    if (!fullAdjectives.Contains(adjective.Key) || full.GetDefaultDeclinatedAdjective(adjective.Key).SequenceEqual(game.GetDefaultDeclinatedAdjective(adjective.Key)))
                        edits.SetDeclinatedCraftingAdjective(adjective.Key, adjective.Value);
                }
            }

            if (m_after != null)
                Merged(edits, m_after);

            return edits.AlteredTexts.Count + edits.AlteredDeclinatedCraftingAdjectives.Count > 0 ? Read(am, edits) : null;
        }

        private LocalizedStringResource Read(AssetManager am, ModifiedLocalizationResource edits)
        {
            using (CasReader casReader = new CasReader(new MemoryStream(Data)))
            using (NativeReader reader = new NativeReader(new MemoryStream(casReader.Read())))
            {
                LocalizedStringResource resource = new LocalizedStringResource();
                resource.Read(reader, am, Entry, edits);
                return resource;
            }
        }

        private static Dictionary<uint, string> Texts(LocalizedStringResource resource)
        {
            Dictionary<uint, string> texts = new Dictionary<uint, string>();
            foreach (var text in resource.GetAllPrimaryTexts())
                texts[text.Item1] = text.Item2;
            return texts;
        }

        private static ModifiedLocalizationResource Merged(ModifiedLocalizationResource existing, ModifiedLocalizationResource edits)
        {
            if (existing == null)
                return edits;
            existing.Merge(edits);
            return existing;
        }
    }
}

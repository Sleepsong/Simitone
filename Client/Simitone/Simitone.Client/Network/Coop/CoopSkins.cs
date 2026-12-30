using FSO.Common.Content;
using FSO.Content;
using FSO.Content.Codecs;
using FSO.Vitaboy;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Lends a guest the host's skins and custom animations for a session, so that Sims look and move the same to both.
    /// They are not added to what the guest can choose from in Create-a-Family.
    /// </summary>
    public static class CoopSkins
    {
        private static readonly List<Action> Undo = new List<Action>();

        public static void Apply(List<KeyValuePair<CoopContentFile, string>> files)
        {
            var content = Content.Get();
            var bcf = content.BCFGlobal;
            foreach (var pair in files)
            {
                if (pair.Key.Kind != CoopContentKind.Skin) continue;
                var name = Path.GetFileName(pair.Key.Name).ToLowerInvariant();
                var file = new LentFile(pair.Value, Path.GetExtension(name));
                switch (Path.GetExtension(name))
                {
                    case ".bmp": Put(EntriesOf(content.AvatarTextures), name, file); break;
                    case ".skn": Put(EntriesOf(content.AvatarMeshes), name, file); break;
                    case ".cfp": Put(EntriesOf(bcf.CFPProvider), name, file); break;
                    case ".bcf":
                    case ".cmx":
                        var parts = file.GetGeneric() as BCF;
                        if (parts == null) throw new InvalidDataException(pair.Key.Name + " could not be read.");
                        Put(EntriesOf(bcf.BCFProvider), name, file);
                        foreach (var anim in parts.Animations)
                        {
                            Put(bcf.AnimHostBCF, anim.Name.ToLowerInvariant(), name);
                            Put(bcf.AnimRealCase, anim.Name.ToLowerInvariant(), anim.Name);
                        }
                        foreach (var skin in parts.Appearances) Put(bcf.SkinHostBCF, skin.Name.ToLowerInvariant(), name);
                        foreach (var skeleton in parts.Skeletons) Put(bcf.SkelHostBCF, skeleton.Name.ToLowerInvariant(), name);
                        break;
                }
            }
        }

        /// <summary>Puts this game's own skins and animations back.</summary>
        public static void Restore()
        {
            for (int i = Undo.Count - 1; i >= 0; i--) Undo[i]();
            Undo.Clear();
        }

        private static void Put(IDictionary table, string key, object value)
        {
            var had = table.Contains(key);
            var old = had ? table[key] : null;
            table[key] = value;
            Undo.Add(() =>
            {
                if (had) table[key] = old;
                else table.Remove(key);
            });
        }

        //the engine keeps where each file is to itself
        private static IDictionary EntriesOf(object provider)
        {
            for (var type = provider?.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField("Entries", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field?.GetValue(provider) is IDictionary entries) return entries;
            }
            throw new InvalidOperationException("This version of FreeSO keeps its skins differently.");
        }

        private class LentFile : IContentReference
        {
            private readonly string FilePath;
            private readonly string Extension;
            private object Loaded;

            public LentFile(string path, string extension)
            {
                FilePath = path;
                Extension = extension;
            }

            public object GetGeneric()
            {
                lock (this) return Loaded ?? (Loaded = GetThrowawayGeneric());
            }

            public object GetThrowawayGeneric()
            {
                using (var stream = File.OpenRead(FilePath)) return SmartCodec.Decode(stream, Extension);
            }
        }
    }
}

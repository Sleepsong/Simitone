using FSO.Common;
using FSO.Content;
using FSO.Content.Framework;
using FSO.Content.TS1;
using FSO.Files.FAR1;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// The link between co-op content sharing and what this game has loaded: lists the object files, floors,
    /// wallpapers and loose skins the game is using, and on a guest swaps in the host's copies for the length of a session.
    /// </summary>
    public static class CoopContentScanner
    {
        public static string CacheRoot { get { return Path.Combine(FSOEnvironment.UserDir, "CoopCache"); } }

        /// <summary>Where a guest keeps the object files it has been sent, for this and later sessions.</summary>
        public static string ObjectCacheDir { get { return Path.Combine(CacheRoot, "Objects"); } }

        //an archive only says which file it is to itself
        private static readonly FieldInfo ArchivePathField = typeof(FAR1Archive).GetField("m_Path", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// Lists and fingerprints every file of this game that has to match for co-op. Call on the game thread; the listing is done
        /// before it returns and the fingerprinting, which reads the files, carries on in the background.
        /// </summary>
        public static Task<CoopManifest> BuildLocalAsync()
        {
            CoopManifest manifest;
            try
            {
                manifest = ListLocalFiles();
            }
            catch (Exception e)
            {
                //better that co-op says it cannot compare objects than that the game stops here
                Console.WriteLine("COOP could not list this game's object files: " + e);
                return Task.FromException<CoopManifest>(e);
            }
            return Task.Run(() =>
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var read = new CoopFingerprints(Path.Combine(CacheRoot, "fingerprints.tsv")).Fill(manifest);
                Console.WriteLine("COOP checked " + manifest.Files.Count + " files (" + read + " read) in " + timer.ElapsedMilliseconds + "ms");
                return manifest;
            });
        }

        private static CoopManifest ListLocalFiles()
        {
            var content = Content.Get();
            var objects = content.WorldObjects;

            //the archive entry behind each object file name, chosen the same way the game chooses it
            var archiveEntries = new Dictionary<string, Far1ProviderEntry<object>>();
            var iffs = new TS1SubProvider<IffFile>(content.TS1Global, ".iff");
            iffs.Init();
            foreach (var item in iffs.ListGeneric())
            {
                var entry = item as Far1ProviderEntry<object>;
                if (entry != null) archiveEntries[BaseName(entry.FarEntry.Filename).ToLowerInvariant()] = entry;
            }

            var files = new Dictionary<string, CoopContentFile>();
            var guids = new Dictionary<CoopContentFile, List<uint>>();
            var skipped = 0;
            lock (objects.Entries)
            {
                foreach (var pair in objects.Entries)
                {
                    var reference = pair.Value;
                    var key = (int)reference.Source + "|" + reference.FileName;
                    if (!files.TryGetValue(key, out var file))
                    {
                        file = Describe(reference, archiveEntries);
                        files[key] = file;
                        if (file != null) guids[file] = new List<uint>();
                    }
                    if (file != null) guids[file].Add((uint)pair.Key);
                    else if (reference.Source == GameObjectSource.Far || reference.Source == GameObjectSource.Standalone) skipped++;
                }
            }
            if (skipped > 0) Console.WriteLine("COOP " + skipped + " objects could not be traced to a file and will not be compared");

            var manifest = new CoopManifest();
            foreach (var pair in guids)
            {
                pair.Key.Guids = pair.Value.ToArray();
                manifest.Files.Add(pair.Key);
            }
            ListSurfaces(manifest, CoopContentKind.Floor, ".flr", "/Floors", content.WorldFloors.Entries.Values.Select(x => new KeyValuePair<ulong, string>(x.ID, x.FileName)));
            ListSurfaces(manifest, CoopContentKind.Wallpaper, ".wll", "/Walls", content.WorldWalls.Entries.Values.Select(x => new KeyValuePair<ulong, string>(x.ID, x.FileName)));
            foreach (var extension in new[] { ".cmx", ".bcf", ".cfp", ".skn", ".bmp" }) ListSkins(manifest, extension);
            return manifest;
        }

        /// <summary>
        /// Adds the floor or wallpaper files behind the given numbers, looked for where the game does: first in its
        /// archives, then loose in the folders named for them.
        /// </summary>
        private static void ListSurfaces(CoopManifest manifest, CoopContentKind kind, string extension, string folder, IEnumerable<KeyValuePair<ulong, string>> entries)
        {
            var content = Content.Get();
            var files = new Dictionary<string, CoopContentFile>();
            foreach (var path in content.TS1AllFiles)
            {
                if (!path.EndsWith(extension) || !path.Replace('\\', '/').Contains(folder)) continue;
                var file = DescribeLoose(Path.Combine(content.TS1BasePath, path));
                if (file != null) files[file.Name.ToLowerInvariant()] = file;
            }
            var archived = new TS1SubProvider<object>(content.TS1Global, extension);
            archived.Init();
            foreach (var item in archived.ListGeneric())
            {
                var file = (item is Far1ProviderEntry<object> entry) ? DescribeArchived(entry) : null;
                if (file != null) files[file.Name.ToLowerInvariant()] = file;
            }
            foreach (var group in entries.Where(x => x.Key >= 256 && x.Value != null).GroupBy(x => x.Value.ToLowerInvariant()))
            {
                if (!files.TryGetValue(group.Key, out var file)) continue;
                file.Kind = kind;
                file.Guids = group.Select(x => (uint)x.Key).ToArray();
                manifest.Files.Add(file);
            }
        }

        /// <summary>Adds the skin files and custom animations that are loose, or came in an archive in Downloads.</summary>
        private static void ListSkins(CoopManifest manifest, string extension)
        {
            var provider = new TS1SubProvider<object>(Content.Get().TS1Global, extension);
            provider.Init();
            foreach (var item in provider.ListGeneric())
            {
                var file = (item is FileContentReference<object> loose) ? DescribeLoose(loose.Filename) :
                    (item is Far1ProviderEntry<object> entry) ? DescribeArchived(entry) : null;
                if (file == null || !file.Download) continue;
                file.Kind = CoopContentKind.Skin;
                manifest.Files.Add(file);
            }
        }

        private static CoopContentFile DescribeLoose(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > int.MaxValue) return null;
            return new CoopContentFile
            {
                Name = Path.GetFileName(path),
                Label = Path.GetFileName(path),
                Download = true,
                Size = (int)info.Length,
                Path = path
            };
        }

        private static CoopContentFile DescribeArchived(Far1ProviderEntry<object> entry)
        {
            var archivePath = ArchivePathField?.GetValue(entry.Archive) as string;
            if (archivePath == null) return null;
            var download = archivePath.Replace('\\', '/').IndexOf("/downloads/", StringComparison.OrdinalIgnoreCase) >= 0;
            var name = BaseName(entry.FarEntry.Filename);
            return new CoopContentFile
            {
                Name = name,
                Label = download ? Path.GetFileName(archivePath) : ExpansionName(archivePath) ?? name,
                Download = download,
                Size = entry.FarEntry.DataLength,
                Path = archivePath,
                Offset = entry.FarEntry.DataOffset
            };
        }

        //the game's folders for its expansion packs: ExpansionPack, ExpansionPack2...
        private static readonly string[] ExpansionNames = { "Livin' Large", "House Party", "Hot Date", "Vacation", "Unleashed", "Superstar", "Makin' Magic" };

        private static string ExpansionName(string path)
        {
            const string folder = "ExpansionPack";
            foreach (var part in path.Replace('\\', '/').Split('/'))
            {
                if (!part.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) continue;
                var number = 1;
                if (part.Length > folder.Length && !int.TryParse(part.Substring(folder.Length), out number)) continue;
                if (number >= 1 && number <= ExpansionNames.Length) return "the " + ExpansionNames[number - 1] + " expansion pack";
            }
            return null;
        }

        /// <summary>
        /// Where the file behind an object is, or null for objects that are not compared: user made Sims
        /// (the host sends those with its neighbourhood) and objects added by Simitone's own patches.
        /// </summary>
        private static CoopContentFile Describe(GameObjectReference reference, Dictionary<string, Far1ProviderEntry<object>> archiveEntries)
        {
            try
            {
                if (reference.Source == GameObjectSource.Standalone)
                {
                    return DescribeLoose(reference.FileName); //which the game only reads from Downloads
                }
                if (reference.Source == GameObjectSource.Far)
                {
                    if (!archiveEntries.TryGetValue((reference.FileName ?? "").ToLowerInvariant(), out var entry)) return null;
                    return DescribeArchived(entry);
                }
            }
            catch (Exception) { }
            return null;
        }

        private static string BaseName(string filename)
        {
            return Path.GetFileName(filename.Replace('\\', '/'));
        }

        #region Guest

        //what each object we replaced pointed at before (null: this game did not have it)
        private static Dictionary<uint, GameObjectReference> Replaced = new Dictionary<uint, GameObjectReference>();

        /// <summary>
        /// Makes this game use the host's copies of the given files (already saved at the given paths) instead of its
        /// own, until <see cref="Restore"/>. Objects can be used on a lot straight away, but are not added to this
        /// game's buy catalogue.
        /// </summary>
        public static void Apply(CoopManifest host, List<KeyValuePair<CoopContentFile, string>> files)
        {
            CoopSurfaces.Apply(host, files);
            CoopSkins.Apply(files);
            var objects = Content.Get().WorldObjects;
            var people = (objects as TS1ObjectProvider)?.PersonGUIDs;
            foreach (var pair in files)
            {
                if (pair.Key.Kind != CoopContentKind.Object) continue;
                //a file can define objects the host takes from elsewhere, so only the ones it listed
                var wanted = new HashSet<uint>(pair.Key.Guids);
                var iff = new IffFile(pair.Value);
                iff.MarkThrowaway();
                var definitions = iff.List<OBJD>();
                if (definitions == null) continue;
                foreach (var objd in definitions)
                {
                    var guid = objd.GUID;
                    if (!wanted.Contains(guid)) continue;
                    lock (objects.Entries)
                    {
                        if (!Replaced.ContainsKey(guid))
                        {
                            objects.Entries.TryGetValue(guid, out var original);
                            Replaced[guid] = original;
                        }
                    }
                    objects.RemoveObject(guid); //also forgets our own copy if it was loaded
                    lock (objects.Entries)
                    {
                        objects.Entries[guid] = new GameObjectReference(objects)
                        {
                            FileName = pair.Value,
                            ID = guid,
                            Name = objd.ChunkLabel,
                            Source = GameObjectSource.Standalone,
                            Group = (short)objd.MasterID,
                            SubIndex = objd.SubIndex,
                            GlobalSimObject = objd.Global == 1 && objd.ObjectType != OBJDType.GiftToken
                        };
                    }
                    if (objd.ObjectType == OBJDType.Person) people?.Add(guid);
                }
            }
            if (Replaced.Count > 0) Console.WriteLine("COOP using the host's copy of " + Replaced.Count + " objects for this session");
        }

        /// <summary>
        /// Puts this game's own files back.
        /// </summary>
        public static void Restore()
        {
            CoopSurfaces.Restore();
            CoopSkins.Restore();
            if (Replaced.Count == 0) return;
            var objects = Content.Get().WorldObjects;
            foreach (var pair in Replaced)
            {
                objects.RemoveObject(pair.Key);
                if (pair.Value != null)
                {
                    lock (objects.Entries) objects.Entries[pair.Key] = pair.Value;
                }
            }
            Replaced.Clear();
        }

        #endregion
    }
}

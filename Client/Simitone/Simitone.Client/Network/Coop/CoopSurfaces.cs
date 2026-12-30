using FSO.Common.Content;
using FSO.Content;
using FSO.Content.Model;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Floors and wallpapers in co-op. The game numbers them in the order it happens to find their files, and painting a
    /// room sends the number. So for a session, a guest numbers its own as the host does, and leaves out any the host lacks.
    /// </summary>
    public static class CoopSurfaces
    {
        private const uint FirstID = 256;  //the ones below are built into the game itself
        private const uint LastID = 65000; //the highest mean pools and such

        private static Dictionary<ushort, FloorReference> OwnFloors;
        private static Dictionary<string, ushort> OwnFloorIDs;
        private static IContentProvider<IffFile> OwnFloorFiles;
        private static int OwnFloorCount;
        private static Dictionary<ushort, WallReference> OwnWalls;
        private static Dictionary<string, ushort> OwnWallIDs;
        private static IContentProvider<IffFile> OwnWallFiles;
        private static int OwnWallCount;

        /// <summary>
        /// Numbers floors and wallpapers as the host's manifest lists them. Files says where the host's copy is of
        /// those this game lacks; the rest are its own.
        /// </summary>
        public static void Apply(CoopManifest host, List<KeyValuePair<CoopContentFile, string>> files)
        {
            var floors = Content.Get().WorldFloors;
            var walls = Content.Get().WorldWalls;

            var floorFiles = Lent(files, CoopContentKind.Floor);
            var newFloors = floors.Entries.Where(x => x.Key < FirstID).ToDictionary(x => x.Key, x => x.Value);
            var floorIDs = new Dictionary<string, ushort>();
            var ownFloors = floors.Entries.Values.Where(x => x.ID >= FirstID).GroupBy(x => x.FileName).ToDictionary(x => x.Key, x => x.First());
            foreach (var file in host.Files.Where(x => x.Kind == CoopContentKind.Floor))
            {
                var name = file.Name.ToLowerInvariant();
                foreach (var number in file.Guids)
                {
                    if (number < FirstID || number >= LastID) throw new InvalidDataException("Bad number for " + name);
                    var id = (ushort)number;
                    var entry = new FloorReference(floors) { ID = id, FileName = name };
                    if (floorFiles.TryGetValue(name, out var path)) Describe(path, out entry.Name, out entry.Price, out entry.Description);
                    else
                    {
                        var own = ownFloors[name];
                        entry.Name = own.Name;
                        entry.Price = own.Price;
                        entry.Description = own.Description;
                    }
                    newFloors[id] = entry;
                    var key = Path.GetFileNameWithoutExtension(name);
                    if (!floorIDs.TryGetValue(key, out var other) || other < id) floorIDs[key] = id; //of two, the game uses the last
                }
            }

            var wallFiles = Lent(files, CoopContentKind.Wallpaper);
            var newWalls = walls.Entries.Where(x => x.Key < FirstID).ToDictionary(x => x.Key, x => x.Value);
            var wallIDs = new Dictionary<string, ushort>();
            var ownWalls = walls.Entries.Values.Where(x => x.ID >= FirstID).GroupBy(x => x.FileName).ToDictionary(x => x.Key, x => x.First());
            foreach (var file in host.Files.Where(x => x.Kind == CoopContentKind.Wallpaper))
            {
                var name = file.Name.ToLowerInvariant();
                foreach (var number in file.Guids)
                {
                    if (number < FirstID || number >= LastID) throw new InvalidDataException("Bad number for " + name);
                    var id = (ushort)number;
                    var entry = new WallReference(walls) { ID = id, FileName = name };
                    if (wallFiles.TryGetValue(name, out var path)) Describe(path, out entry.Name, out entry.Price, out entry.Description);
                    else
                    {
                        var own = ownWalls[name];
                        entry.Name = own.Name;
                        entry.Price = own.Price;
                        entry.Description = own.Description;
                    }
                    newWalls[id] = entry;
                    var key = Path.GetFileNameWithoutExtension(name);
                    if (!wallIDs.TryGetValue(key, out var other) || other < id) wallIDs[key] = id; //of two, the game uses the last
                }
            }

            if (files.All(x => x.Key.Kind != CoopContentKind.Floor && x.Key.Kind != CoopContentKind.Wallpaper) &&
                newFloors.Count == floors.Entries.Count && newFloors.All(x => floors.Entries.TryGetValue(x.Key, out var own) && own.FileName == x.Value.FileName) &&
                newWalls.Count == walls.Entries.Count && newWalls.All(x => walls.Entries.TryGetValue(x.Key, out var own) && own.FileName == x.Value.FileName))
            {
                return; //the same already
            }

            //nothing above changed anything, so if it failed our own are still in place
            OwnFloors = floors.Entries;
            OwnFloorIDs = floors.DynamicFloorFromID;
            OwnFloorFiles = floors.Floors;
            OwnFloorCount = floors.NumFloors;
            OwnWalls = walls.Entries;
            OwnWallIDs = walls.DynamicWallFromID;
            OwnWallFiles = walls.Walls;
            OwnWallCount = walls.NumWalls;
            Forget();
            floors.Entries = newFloors;
            floors.DynamicFloorFromID = floorIDs;
            floors.Floors = new LentFiles(floorFiles, OwnFloorFiles);
            floors.NumFloors = newFloors.Keys.DefaultIfEmpty().Max() + 1;
            walls.Entries = newWalls;
            walls.DynamicWallFromID = wallIDs;
            walls.Walls = new LentFiles(wallFiles, OwnWallFiles);
            walls.NumWalls = newWalls.Keys.DefaultIfEmpty().Max() + 1;
        }

        /// <summary>Puts this game's own floors and wallpapers back.</summary>
        public static void Restore()
        {
            if (OwnFloors == null) return;
            var floors = Content.Get().WorldFloors;
            var walls = Content.Get().WorldWalls;
            floors.Entries = OwnFloors;
            floors.DynamicFloorFromID = OwnFloorIDs;
            floors.Floors = OwnFloorFiles;
            floors.NumFloors = OwnFloorCount;
            walls.Entries = OwnWalls;
            walls.DynamicWallFromID = OwnWallIDs;
            walls.Walls = OwnWallFiles;
            walls.NumWalls = OwnWallCount;
            OwnFloors = null;
            Forget();
        }

        /// <summary>Drops the graphics loaded so far, which are kept by number.</summary>
        private static void Forget()
        {
            Forget(Content.Get().WorldFloors);
            Forget(Content.Get().WorldWalls);
        }

        private static void Forget(object provider)
        {
            var field = provider.GetType().GetField("ById", BindingFlags.NonPublic | BindingFlags.Instance);
            var loaded = field?.GetValue(provider) as IDictionary;
            if (loaded == null) throw new InvalidOperationException("This version of FreeSO keeps its floors and wallpapers differently.");
            foreach (var id in loaded.Keys.Cast<ushort>().Where(x => x >= FirstID).ToList()) loaded.Remove(id);
        }

        private static Dictionary<string, string> Lent(List<KeyValuePair<CoopContentFile, string>> files, CoopContentKind kind)
        {
            var result = new Dictionary<string, string>();
            foreach (var pair in files)
            {
                if (pair.Key.Kind == kind) result[pair.Key.Name.ToLowerInvariant()] = pair.Value;
            }
            return result;
        }

        private static void Describe(string path, out string name, out int price, out string description)
        {
            var strings = new IffFile(path).Get<STR>(0);
            if (strings == null) throw new InvalidDataException(Path.GetFileName(path) + " is not a floor or wallpaper.");
            name = strings.GetString(0);
            int.TryParse(strings.GetString(1), out price);
            description = strings.GetString(2);
        }

        /// <summary>The host's copies of some files, and this game's own for the rest.</summary>
        private class LentFiles : IContentProvider<IffFile>
        {
            private readonly Dictionary<string, string> Paths;
            private readonly Dictionary<string, IffFile> Loaded = new Dictionary<string, IffFile>();
            private readonly IContentProvider<IffFile> Own;

            public LentFiles(Dictionary<string, string> paths, IContentProvider<IffFile> own)
            {
                Paths = paths;
                Own = own;
            }

            public IffFile Get(string name)
            {
                var key = name.ToLowerInvariant();
                if (!Paths.TryGetValue(key, out var path)) return Own.Get(name);
                lock (Loaded)
                {
                    if (!Loaded.TryGetValue(key, out var file)) Loaded[key] = file = new IffFile(path);
                    return file;
                }
            }

            public IffFile Get(ulong id) { return Own.Get(id); }
            public IffFile Get(uint type, uint fileID) { return Own.Get(type, fileID); }
            public IffFile Get(ContentID id) { return (id.FileName != null) ? Get(id.FileName) : Own.Get(id); }
            public List<IContentReference<IffFile>> List() { return Own.List(); }
        }
    }
}

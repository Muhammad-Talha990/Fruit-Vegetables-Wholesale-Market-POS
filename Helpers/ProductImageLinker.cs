using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PMC_Wholesale_POS.Helpers
{
    /// <summary>
    /// Matches catalog item names to bundled files in Assets/Products.
    /// Stores portable relative paths such as Assets/Products/Okra.png.
    /// </summary>
    public static class ProductImageLinker
    {
        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

        private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ladyfinger"] = new[] { "okra", "ladyfinger" },
            ["okra"] = new[] { "okra", "ladyfinger" },
            ["bhindi"] = new[] { "okra", "ladyfinger" },
            ["greenchili"] = new[] { "chillie", "chilli", "chili" },
            ["greenchilli"] = new[] { "chillie", "chilli", "chili" },
            ["chili"] = new[] { "chillie", "chilli", "chili" },
            ["chilli"] = new[] { "chillie", "chilli", "chili" },
            ["cucumber"] = new[] { "cocumber", "cucumber" },
            ["cauliflower"] = new[] { "cauliflower" },
            ["zucchini"] = new[] { "zuchinni", "zucchini" },
            ["apricot"] = new[] { "appricot", "apricot" },
            ["tinda"] = new[] { "tenda", "tinda", "applegourd" },
            ["tenda"] = new[] { "tenda", "tinda", "applegourd" },
            ["applegourd"] = new[] { "applegourd", "tenda", "tinda" },
            ["ridgegourd"] = new[] { "ridgegourd" },
            ["sweetlime"] = new[] { "sweetlime", "lime" },
            ["mosambi"] = new[] { "sweetlime", "lime" },
            ["musambi"] = new[] { "sweetlime", "lime" },
            ["lime"] = new[] { "lime", "lemon" },
            ["lemon"] = new[] { "lemon", "lime" },
            ["jamun"] = new[] { "javaplum" },
            ["javaplum"] = new[] { "javaplum" },
            ["brinjal"] = new[] { "eggplant" },
            ["eggplant"] = new[] { "eggplant" },
            ["lauki"] = new[] { "bottlegourd", "longbottlegourd" },
            ["bottlegourd"] = new[] { "bottlegourd" },
            ["karela"] = new[] { "bittergourd" },
            ["bittergourd"] = new[] { "bittergourd" },
            ["arvi"] = new[] { "taroroot" },
            ["colocasia"] = new[] { "taroroot" },
            ["taroroot"] = new[] { "taroroot" },
            ["chickoo"] = new[] { "sapodilla" },
            ["chikoo"] = new[] { "sapodilla" },
            ["chiku"] = new[] { "sapodilla" },
            ["sapodilla"] = new[] { "sapodilla" },
            ["shahtoot"] = new[] { "mulberry" },
            ["mulberry"] = new[] { "mulberry" },
            ["clusterbeans"] = new[] { "clusterbeans" },
            ["guar"] = new[] { "clusterbeans" },
            ["gwarphali"] = new[] { "clusterbeans" },
            ["moringa"] = new[] { "moringa" },
            ["drumstick"] = new[] { "moringa" },
            ["redcabbage"] = new[] { "redcabbage", "cabbage" },
            ["greenmango"] = new[] { "greenmango", "mango" },
            ["kairi"] = new[] { "greenmango" },
            ["mustardgreens"] = new[] { "mustardgreen" },
            ["mustardgreen"] = new[] { "mustardgreen" },
            ["sarson"] = new[] { "mustardgreen" },
            ["waterchestnut"] = new[] { "waterchestnut" },
            ["singhara"] = new[] { "waterchestnut" },
            ["blackcurrant"] = new[] { "blackcurrant" },
            ["orchidtree"] = new[] { "orchidtree" },
            ["kachnar"] = new[] { "orchidtree" },
            ["sugarcane"] = new[] { "sugarcane" },
            ["ganna"] = new[] { "sugarcane" },
            ["loquat"] = new[] { "loquat" },
            ["tamarind"] = new[] { "tamarind" },
            ["imli"] = new[] { "tamarind" },
            ["persimmon"] = new[] { "persimmon" },
            ["avocado"] = new[] { "avocado" },
            ["grapefruit"] = new[] { "grapefruit" },
            ["chakotra"] = new[] { "grapefruit" },
            ["galiamelon"] = new[] { "melon" },
            ["muskmelon"] = new[] { "melon" },
            ["springonion"] = new[] { "onion" },
            ["capsicum"] = new[] { "capsicum" },
            ["grapes"] = new[] { "grape", "grapes" },
            ["date"] = new[] { "dates", "date" },
        };

        public static string? FindRelativePath(string? itemName)
        {
            var fileName = FindFileName(itemName);
            return string.IsNullOrWhiteSpace(fileName)
                ? null
                : Path.Combine("Assets", "Products", fileName).Replace('\\', '/');
        }

        public static string? ResolveExistingPath(string? imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath)) return null;

            // Custom uploads are stored as absolute paths (item-{id}.jpg). Do not use
            // File.Exists on a relative path — that follows the process CWD.
            if (Path.IsPathRooted(imagePath) && File.Exists(imagePath))
                return Path.GetFullPath(imagePath);

            var fileName = Path.GetFileName(imagePath);
            if (string.IsNullOrWhiteSpace(fileName)) return null;

            foreach (var folder in GetProductImageFolders())
            {
                var candidate = Path.Combine(folder, fileName);
                if (File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }

            var fromBase = Path.Combine(
                AppContext.BaseDirectory,
                imagePath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(fromBase) ? Path.GetFullPath(fromBase) : null;
        }

        public static string LocalCatalogFolder { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PMC_Wholesale_POS", "Images", "Catalog");

        /// <summary>
        /// Copies Assets/Products into LocalAppData so WPF can load files from a path
        /// that does not contain '&amp;' (the project folder name breaks file URIs).
        /// </summary>
        public static void SyncBundledImagesToLocalCatalog()
        {
            try
            {
                Directory.CreateDirectory(LocalCatalogFolder);
                var copied = 0;
                foreach (var folder in GetBundledProductFolders())
                {
                    foreach (var file in Directory.EnumerateFiles(folder))
                    {
                        var ext = Path.GetExtension(file);
                        if (!ImageExtensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var dest = Path.Combine(LocalCatalogFolder, Path.GetFileName(file));
                        var srcInfo = new FileInfo(file);
                        var destInfo = new FileInfo(dest);
                        if (!destInfo.Exists || srcInfo.LastWriteTimeUtc > destInfo.LastWriteTimeUtc || srcInfo.Length != destInfo.Length)
                        {
                            File.Copy(file, dest, overwrite: true);
                            copied++;
                        }
                    }
                }

                if (copied > 0)
                    AppLogger.Info($"Synced {copied} product image(s) to {LocalCatalogFolder}");
            }
            catch (Exception ex)
            {
                AppLogger.Warning("Could not sync product images to local catalog.", ex);
            }
        }

        public static IEnumerable<string> GetProductImageFolders()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (seen.Add(LocalCatalogFolder) && Directory.Exists(LocalCatalogFolder))
                yield return LocalCatalogFolder;

            foreach (var folder in GetBundledProductFolders())
            {
                if (seen.Add(folder))
                    yield return folder;
            }
        }

        private static IEnumerable<string> GetBundledProductFolders()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var folder = Path.Combine(dir.FullName, "Assets", "Products");
                if (seen.Add(folder) && Directory.Exists(folder))
                    yield return folder;
            }
        }

        private static string? FindFileName(string? itemName)
        {
            var index = BuildIndex();
            if (index.Count == 0) return null;

            foreach (var stem in GetLookupStems(itemName))
            {
                if (index.TryGetValue(stem, out var fileName))
                    return fileName;
            }

            var nameKey = NormalizeKey(itemName);
            if (nameKey.Length < 4) return null;

            return index
                .Where(kv => kv.Key.Length >= 4 && (kv.Key.Contains(nameKey) || nameKey.Contains(kv.Key)))
                .OrderByDescending(kv => kv.Key.Length)
                .Select(kv => kv.Value)
                .FirstOrDefault();
        }

        private static IEnumerable<string> GetLookupStems(string? itemName)
        {
            var key = NormalizeKey(itemName);
            if (key.Length == 0) yield break;

            yield return key;
            if (Aliases.TryGetValue(key, out var aliases))
            {
                foreach (var alias in aliases)
                    yield return NormalizeKey(alias);
            }
        }

        private static Dictionary<string, string> BuildIndex()
        {
            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in GetProductImageFolders())
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(folder))
                    {
                        var ext = Path.GetExtension(file);
                        if (!ImageExtensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var stem = NormalizeKey(Path.GetFileNameWithoutExtension(file));
                        if (stem.Length == 0 || index.ContainsKey(stem)) continue;
                        index[stem] = Path.GetFileName(file);
                    }
                }
                catch
                {
                    // ignore unreadable folders
                }
            }

            return index;
        }

        private static string NormalizeKey(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return new string(value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }
    }
}

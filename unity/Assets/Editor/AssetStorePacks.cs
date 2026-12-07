using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Importe depuis les packs de l'Asset Store les seuls fichiers dont le projet a besoin : les
    /// modèles référencés par les prefabs et la scène, avec leurs maillages, matériaux et textures.
    /// Les packs sont lus dans le cache de téléchargement de Unity ; les fichiers gardent leur GUID.
    /// </summary>
    [InitializeOnLoad]
    public static class AssetStorePacks
    {
        private readonly struct Pack
        {
            public readonly string Name, Folder, Url;

            public Pack(string name, string folder, string url)
            {
                Name = name;
                Folder = folder;
                Url = url;
            }

            public string FileName => Name + ".unitypackage";
        }

        private static readonly Pack[] Packs =
        {
            new Pack("Furniture Mega Pack - Free", "Assets/Furniture Mega Pack",
                "https://assetstore.unity.com/packages/package/330002"),
            new Pack("Low Poly Furniture Pack Free by IGS", "Assets/LowPolyFurniturePackFree",
                "https://assetstore.unity.com/packages/package/389770"),
        };

        private static readonly Regex GuidReference = new Regex(@"guid: ([0-9a-f]{32})");
        private const string PromptKey = "AGL3D.AssetStorePacks.Prompted";
        private const long MaxTextSize = 4 * 1024 * 1024;

        static AssetStorePacks()
        {
            // Une fois par session, si un pack manque à l'ouverture du projet.
            if (Application.isBatchMode || SessionState.GetBool(PromptKey, false)) return;
            SessionState.SetBool(PromptKey, true);
            EditorApplication.delayCall += () =>
            {
                if (Packs.All(p => AssetDatabase.IsValidFolder(p.Folder))) return;
                if (EditorUtility.DisplayDialog("Packs de l'Asset Store",
                        "Des meubles viennent de packs de l'Asset Store absents du projet. Les importer maintenant ?",
                        "Importer", "Plus tard"))
                    Import();
            };
        }

        [MenuItem("AGL3D/Importer les packs de l'Asset Store")]
        public static void Import()
        {
            var needed = ProjectReferences();
            int written = 0;
            try
            {
                foreach (var pack in Packs)
                {
                    var file = FindInCache(pack);
                    if (file == null)
                    {
                        bool open = EditorUtility.DisplayDialog(pack.Name,
                            "Pack introuvable dans le cache de l'Asset Store. Ajoutez-le à votre compte, puis " +
                            "téléchargez-le dans Window > Package Manager > My Assets (bouton Download, sans l'importer).",
                            "Ouvrir sa page", "Annuler");
                        if (open) Application.OpenURL(pack.Url);
                        continue;
                    }
                    written += ImportFrom(pack, file, needed);
                }
            }
            catch (OperationCanceledException)
            {
                Debug.Log("[AssetStorePacks] Import annulé.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            AssetDatabase.Refresh();
            Debug.Log($"[AssetStorePacks] {written} fichiers importés.");
        }

        /// <summary>GUID cités par les assets du projet hors packs (prefabs, scènes, matériaux).</summary>
        private static HashSet<string> ProjectReferences()
        {
            var guids = new HashSet<string>();
            string[] extensions = { ".prefab", ".unity", ".asset", ".mat", ".controller" };
            foreach (var file in Directory.GetFiles("Assets", "*", SearchOption.AllDirectories))
            {
                var path = file.Replace('\\', '/');
                if (!extensions.Contains(Path.GetExtension(path))) continue;
                if (Packs.Any(p => path.StartsWith(p.Folder + "/"))) continue;
                foreach (Match m in GuidReference.Matches(File.ReadAllText(path))) guids.Add(m.Groups[1].Value);
            }
            return guids;
        }

        /// <summary>Cherche le .unitypackage dans le cache de téléchargement de l'Asset Store.</summary>
        private static string FindInCache(Pack pack)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var roots = new[]
            {
                Environment.GetEnvironmentVariable("ASSETSTORE_CACHE_PATH"),
                Path.Combine(home, "Library/Unity/Asset Store-5.x"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unity/Asset Store-5.x"),
                Path.Combine(home, ".local/share/unity3d/Asset Store-5.x"),
            };
            return roots
                .Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r))
                .SelectMany(r => Directory.GetFiles(r, pack.FileName, SearchOption.AllDirectories))
                .FirstOrDefault();
        }

        /// <summary>
        /// Deux lectures du paquet : la première relève les chemins et les textes (YAML et .meta)
        /// pour suivre les dépendances, la seconde écrit les fichiers retenus.
        /// </summary>
        private static int ImportFrom(Pack pack, string file, HashSet<string> needed)
        {
            var paths = new Dictionary<string, string>();
            var texts = new Dictionary<string, StringBuilder>();
            ReadPackage(file, $"{pack.Name} : analyse", (guid, entry, size, read) =>
            {
                if (entry == "pathname") paths[guid] = Encoding.UTF8.GetString(read()).Split('\n')[0].Trim();
                else if (entry == "asset.meta" || (entry == "asset" && size < MaxTextSize)) AppendText(texts, guid, read());
            });

            var keep = new HashSet<string>();
            var queue = new Queue<string>(needed.Where(paths.ContainsKey));
            while (queue.Count > 0)
            {
                var guid = queue.Dequeue();
                if (!keep.Add(guid) || !texts.TryGetValue(guid, out var text)) continue;
                foreach (Match m in GuidReference.Matches(text.ToString()))
                    if (paths.ContainsKey(m.Groups[1].Value)) queue.Enqueue(m.Groups[1].Value);
            }
            keep.RemoveWhere(guid => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)));
            if (keep.Count == 0) return 0;

            int written = 0;
            ReadPackage(file, $"{pack.Name} : import", (guid, entry, _, read) =>
            {
                if (!keep.Contains(guid) || (entry != "asset" && entry != "asset.meta")) return;
                var target = entry == "asset" ? paths[guid] : paths[guid] + ".meta";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, read());
                if (entry == "asset") written++;
            });
            return written;
        }

        /// <summary>Garde le contenu des fichiers texte de Unity (YAML ou .meta), ignore les binaires.</summary>
        private static void AppendText(Dictionary<string, StringBuilder> texts, string guid, byte[] data)
        {
            if (data.Length < 5 || Encoding.ASCII.GetString(data, 0, 5) is not ("%YAML" or "fileF")) return;
            if (!texts.TryGetValue(guid, out var text)) texts[guid] = text = new StringBuilder();
            text.Append(Encoding.UTF8.GetString(data));
        }

        /// <summary>
        /// Parcourt l'archive (tar compressé en gzip) : chaque fichier est « guid/entrée ».
        /// <c>read</c> lit le contenu ; s'il n'est pas appelé, le contenu est sauté.
        /// </summary>
        private static void ReadPackage(string file, string title, Action<string, string, long, Func<byte[]>> visit)
        {
            using var stream = File.OpenRead(file);
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            var header = new byte[512];
            while (ReadExactly(gzip, header, 512) && header[0] != 0)
            {
                string name = Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0');
                long size = Convert.ToInt64(Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' '), 8);
                long padded = (size + 511) / 512 * 512;
                bool consumed = false;

                int slash = name.IndexOf('/');
                if (header[156] == (byte)'0' && slash > 0)
                {
                    visit(name.Substring(0, slash), name.Substring(slash + 1), size, () =>
                    {
                        consumed = true;
                        var data = new byte[size];
                        ReadExactly(gzip, data, (int)size);
                        Skip(gzip, padded - size);
                        return data;
                    });
                }
                if (!consumed) Skip(gzip, padded);

                if (EditorUtility.DisplayCancelableProgressBar("Packs de l'Asset Store", title, (float)stream.Position / stream.Length))
                    throw new OperationCanceledException();
            }
        }

        private static bool ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int n = stream.Read(buffer, offset, count - offset);
                if (n == 0) return false;
                offset += n;
            }
            return true;
        }

        private static void Skip(Stream stream, long count)
        {
            var buffer = new byte[81920];
            while (count > 0)
            {
                int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
                if (n == 0) return;
                count -= n;
            }
        }
    }
}

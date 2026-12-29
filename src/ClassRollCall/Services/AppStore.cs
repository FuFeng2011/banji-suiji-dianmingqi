using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using ClassRollCall.Core;

namespace ClassRollCall.Services
{
    public sealed class AppStore
    {
        private readonly string _directory;
        private readonly string _rosterPath;
        private readonly string _weightsPath;

        public AppStore() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClassRollCall")) { }

        public AppStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A storage directory is required.", "directory");
            _directory = directory;
            _rosterPath = Path.Combine(directory, "roster.txt");
            _weightsPath = Path.Combine(directory, "weights.txt");
        }

        public string RosterPath { get { return _rosterPath; } }
        public string WeightsPath { get { return _weightsPath; } }

        public List<string> LoadRoster()
        {
            var roster = new List<string>();
            if (!File.Exists(_rosterPath)) return roster;
            string text = ReadTextFile(_rosterPath);
            RosterRules.Merge(roster, text);
            return roster;
        }

        public void SaveRoster(IEnumerable<string> names)
        {
            Directory.CreateDirectory(_directory);
            var builder = new StringBuilder();
            foreach (string name in names) builder.AppendLine(name);
            WriteAtomically(_rosterPath, builder.ToString(), new UTF8Encoding(false));
        }

        public Dictionary<string, int> LoadWeights()
        {
            var weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(_weightsPath)) return weights;
            string text = ReadTextFile(_weightsPath);
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string name;
                try { name = Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(0, tab))); }
                catch (FormatException) { continue; }
                int value;
                if (!int.TryParse(line.Substring(tab + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) continue;
                if (name.Length == 0 || value < WeightRules.MinWeight || value > WeightRules.MaxWeight) continue;
                weights[name] = value;
            }
            return weights;
        }

        public void SaveWeights(IEnumerable<KeyValuePair<string, int>> weights)
        {
            if (weights == null) throw new ArgumentNullException("weights");
            Directory.CreateDirectory(_directory);
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in weights.Where(delegate(KeyValuePair<string, int> item) { return !string.IsNullOrEmpty(item.Key); }).OrderBy(delegate(KeyValuePair<string, int> item) { return item.Key; }, StringComparer.Ordinal))
            {
                string encodedName = Convert.ToBase64String(Encoding.UTF8.GetBytes(pair.Key));
                builder.Append(encodedName).Append('\t').Append(WeightRules.Clamp(pair.Value).ToString(CultureInfo.InvariantCulture)).AppendLine();
            }
            WriteAtomically(_weightsPath, builder.ToString(), new UTF8Encoding(false));
        }

        public static bool IsStorageException(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException || ex is NotSupportedException || ex is ArgumentException;
        }

        public static string ReadTextFile(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                // A damaged saved file must not stop the app; keep readable names and replace bad bytes.
                return new UTF8Encoding(false, false).GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding("GB18030").GetString(bytes);
            }
        }

        private static void WriteAtomically(string path, string content, Encoding encoding)
        {
            string directory = Path.GetDirectoryName(path);
            string tempPath = Path.Combine(directory, ".tmp-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(tempPath, content, encoding);
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null, true);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch (Exception ex)
                {
                    if (!IsStorageException(ex)) throw;
                }
            }
        }
    }
}
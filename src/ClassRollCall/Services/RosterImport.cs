using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ClassRollCall.Core;

namespace ClassRollCall.Services
{
    public sealed class RosterImportException : Exception
    {
        public RosterImportException(string message) : base(message) { }
        public RosterImportException(string message, Exception inner) : base(message, inner) { }
    }

    public static class RosterImport
    {
        private const long MaxXmlEntryBytes = 16 * 1024 * 1024;
        private const int MaxSheetColumns = 256;
        private static readonly HashSet<string> NameHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "姓名", "名字", "学生姓名", "学员姓名", "同学姓名", "学生名字", "学员名字", "成员", "成员姓名", "人员", "人员姓名", "name", "studentname", "fullname"
        };
        private static readonly HashSet<string> NonNameWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "姓名", "名字", "学生姓名", "学员姓名", "同学姓名", "学生名字", "学员名字", "学生", "学员", "同学", "成员", "人员", "序号", "编号", "学号", "考号", "班别", "班级", "年级", "学校", "学院", "专业", "性别", "年龄", "备注", "说明", "电话", "手机", "手机号", "联系方式", "住址", "地址", "身份证号", "合计", "总计", "小计", "共计", "人数", "名单", "学生名单", "花名册", "班主任", "任课教师", "备注信息", "name", "studentname", "fullname", "no", "id"
        };

        public static IList<string> ReadNames(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new RosterImportException("没有选择名单文件。");
            string extension = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            string text;
            switch (extension)
            {
                case ".txt":
                    return FilterPlainNames(RosterRules.ParseNames(AppStore.ReadTextFile(path)));
                case ".csv":
                    text = AppStore.ReadTextFile(path);
                    return ExtractNames(ParseDelimited(text, ','));
                case ".tsv":
                    text = AppStore.ReadTextFile(path);
                    return ExtractNames(ParseDelimited(text, '\t'));
                case ".xlsx":
                    return ReadXlsxNames(path);
                default:
                    throw new RosterImportException("暂不支持这种文件。请选择 txt、csv、tsv 或 xlsx 格式的名单。");
            }
        }

        private static List<string> FilterPlainNames(IEnumerable<string> names)
        {
            var result = new List<string>();
            foreach (string name in names)
            {
                string compact = Compact(name);
                if (compact.Length == 0 || IsNameHeader(compact) || NonNameWords.Contains(compact)) continue;
                result.Add(name);
            }
            return result;
        }

        private static List<List<string>> ParseDelimited(string text, char delimiter)
        {
            var rows = new List<List<string>>();
            if (string.IsNullOrEmpty(text)) return rows;
            var row = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else quoted = false;
                    }
                    else field.Append(c);
                    continue;
                }
                if (c == '"' && field.Length == 0) { quoted = true; continue; }
                if (c == delimiter) { row.Add(field.ToString()); field.Length = 0; continue; }
                if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(field.ToString()); field.Length = 0;
                    rows.Add(row); row = new List<string>();
                    continue;
                }
                field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                rows.Add(row);
            }
            return rows;
        }

        private static List<string> ExtractNames(IList<List<string>> sourceRows)
        {
            var rows = new List<List<string>>();
            if (sourceRows != null)
            {
                foreach (List<string> source in sourceRows)
                {
                    var cleaned = new List<string>();
                    if (source != null) foreach (string cell in source) cleaned.Add((cell ?? string.Empty).Trim().Trim('\uFEFF').Trim());
                    if (cleaned.Any(delegate(string value) { return value.Length > 0; })) rows.Add(cleaned);
                }
            }
            var result = new List<string>();
            if (rows.Count == 0) return result;

            // Explicit table headers are the strongest signal of the name column.
            int headerRow = -1, headerColumn = -1;
            int scanRows = Math.Min(rows.Count, 10);
            for (int r = 0; r < scanRows && headerRow < 0; r++)
            {
                for (int c = 0; c < rows[r].Count; c++)
                {
                    if (IsNameHeader(rows[r][c])) { headerRow = r; headerColumn = c; break; }
                }
            }
            if (headerColumn >= 0)
            {
                for (int r = headerRow + 1; r < rows.Count; r++)
                {
                    if (headerColumn < rows[r].Count) AddCellNames(rows[r][headerColumn], result);
                }
                if (result.Count > 0) return result;
            }

            int columns = rows.Max(delegate(List<string> row) { return row.Count; });
            if (columns == 0) return result;
            if (rows.Count == 1 || columns == 1)
            {
                foreach (List<string> row in rows) foreach (string cell in row) AddCellNames(cell, result);
                return result;
            }

            // Headerless sheet: choose the column containing the most plausible names.
            int bestColumn = -1, bestScore = 0;
            for (int c = 0; c < columns; c++)
            {
                int score = 0;
                foreach (List<string> row in rows)
                {
                    if (c >= row.Count) continue;
                    foreach (string token in RosterRules.ParseNames(row[c])) if (IsPlausibleName(token)) score++;
                }
                if (score > bestScore) { bestScore = score; bestColumn = c; }
            }
            if (bestColumn >= 0)
            {
                foreach (List<string> row in rows) if (bestColumn < row.Count) AddCellNames(row[bestColumn], result);
            }
            return result;
        }

        private static void AddCellNames(string cell, List<string> target)
        {
            foreach (string token in RosterRules.ParseNames(cell))
            {
                if (IsPlausibleName(token)) target.Add(token);
            }
        }

        private static bool IsNameHeader(string value)
        {
            string compact = Compact(value);
            if (compact.Length == 0) return false;
            if (NameHeaders.Contains(compact)) return true;
            return compact.IndexOf("姓名", StringComparison.Ordinal) >= 0 && compact.Length <= 12;
        }

        private static bool IsPlausibleName(string raw)
        {
            string value = (raw ?? string.Empty).Trim().Trim('\uFEFF').Trim();
            if (value.Length == 0 || value.Length > 40) return false;
            string compact = Compact(value);
            if (IsNameHeader(compact) || NonNameWords.Contains(compact)) return false;
            if (compact.IndexOf("名单", StringComparison.Ordinal) >= 0 || compact.IndexOf("花名册", StringComparison.Ordinal) >= 0 || compact.IndexOf("点名册", StringComparison.Ordinal) >= 0 || compact.IndexOf("统计表", StringComparison.Ordinal) >= 0 || compact.IndexOf("信息表", StringComparison.Ordinal) >= 0 || compact.IndexOf("签到表", StringComparison.Ordinal) >= 0) return false;
            bool hasLetter = false;
            foreach (char c in value)
            {
                if (c >= '0' && c <= '9') return false;
                if (char.IsLetter(c)) { hasLetter = true; continue; }
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark) continue;
                if (char.IsWhiteSpace(c)) continue;
                if (c == '·' || c == '•' || c == '-' || c == '—' || c == '’' || c == '\'' || c == '.') continue;
                return false;
            }
            return hasLetter;
        }

        private static string Compact(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            foreach (char c in value.Trim().Trim('\uFEFF'))
            {
                if (char.IsWhiteSpace(c)) continue;
                if (c == '*' || c == '＊' || c == '：' || c == ':') continue;
                builder.Append(char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }

        // ------------------------------------------------------------------
        // Minimal, local-only XLSX reader. Only cell values are read; macros are never executed.
        // ------------------------------------------------------------------
        private static List<string> ReadXlsxNames(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, false))
                {
                    XDocument workbook = LoadXml(archive, "xl/workbook.xml", true);
                    List<string> shared = ReadSharedStrings(archive);
                    var relationships = new Dictionary<string, string>(StringComparer.Ordinal);
                    XDocument relDoc = LoadXml(archive, "xl/_rels/workbook.xml.rels", false);
                    if (relDoc != null)
                    {
                        foreach (XElement rel in relDoc.Descendants().Where(delegate(XElement e) { return e.Name.LocalName == "Relationship"; }))
                        {
                            string id = Attribute(rel, "Id");
                            string target = Attribute(rel, "Target");
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target)) relationships[id] = target;
                        }
                    }
                    var sheetPaths = new List<string>();
                    foreach (XElement sheet in workbook.Descendants().Where(delegate(XElement e) { return e.Name.LocalName == "sheet"; }))
                    {
                        string id = Attribute(sheet, "id");
                        string target;
                        if (!string.IsNullOrEmpty(id) && relationships.TryGetValue(id, out target))
                        {
                            Uri baseUri = new Uri("http://local/xl/workbook.xml");
                            string resolved = new Uri(baseUri, target).AbsolutePath.TrimStart('/');
                            if (!sheetPaths.Contains(resolved)) sheetPaths.Add(resolved);
                        }
                    }
                    if (sheetPaths.Count == 0)
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries.Where(delegate(ZipArchiveEntry e) { return e.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase); }).OrderBy(delegate(ZipArchiveEntry e) { return e.FullName; }))
                            sheetPaths.Add(entry.FullName);
                    }
                    foreach (string sheetPath in sheetPaths)
                    {
                        XDocument sheet = LoadXml(archive, sheetPath, false);
                        if (sheet == null) continue;
                        List<string> names = ExtractNames(ReadWorksheetRows(sheet, shared));
                        if (names.Count > 0) return names;
                    }
                    return new List<string>();
                }
            }
            catch (RosterImportException) { throw; }
            catch (InvalidDataException ex) { throw new RosterImportException("这个文件不是完整的 xlsx 工作簿，或者已经损坏，无法读取。", ex); }
            catch (XmlException ex) { throw new RosterImportException("这个 xlsx 文件里的表格内容已损坏，无法识别姓名。", ex); }
            catch (NotSupportedException ex) { throw new RosterImportException("这个 xlsx 文件使用了暂不支持的加密或压缩方式。", ex); }
        }

        private static ZipArchiveEntry FindEntry(ZipArchive archive, string path)
        {
            string wanted = path.Replace('\\', '/').TrimStart('/');
            return archive.Entries.FirstOrDefault(delegate(ZipArchiveEntry entry) { return string.Equals(entry.FullName.Replace('\\', '/'), wanted, StringComparison.OrdinalIgnoreCase); });
        }

        private static XDocument LoadXml(ZipArchive archive, string path, bool required)
        {
            ZipArchiveEntry entry = FindEntry(archive, path);
            if (entry == null)
            {
                if (required) throw new RosterImportException("这个 xlsx 文件缺少必要的工作表内容，无法读取。");
                return null;
            }
            if (entry.Length > MaxXmlEntryBytes) throw new RosterImportException("这个表格的内部内容太大，无法安全读取。");
            using (Stream stream = entry.Open())
            using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXmlEntryBytes }))
            {
                return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            }
        }

        private static string Attribute(XElement element, string localName)
        {
            XAttribute attribute = element.Attributes().FirstOrDefault(delegate(XAttribute a) { return string.Equals(a.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase); });
            return attribute == null ? string.Empty : attribute.Value;
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            var result = new List<string>();
            XDocument document = LoadXml(archive, "xl/sharedStrings.xml", false);
            if (document == null) return result;
            foreach (XElement item in document.Descendants().Where(delegate(XElement e) { return e.Name.LocalName == "si"; }))
            {
                var builder = new StringBuilder();
                foreach (XElement text in item.Descendants().Where(delegate(XElement e) { return e.Name.LocalName == "t" && !e.Ancestors().Any(delegate(XElement a) { return a.Name.LocalName == "rPh"; }); }))
                    builder.Append(text.Value);
                result.Add(builder.ToString());
            }
            return result;
        }

        private static List<List<string>> ReadWorksheetRows(XDocument sheet, IList<string> sharedStrings)
        {
            var rows = new List<List<string>>();
            XElement sheetData = sheet.Descendants().FirstOrDefault(delegate(XElement e) { return e.Name.LocalName == "sheetData"; });
            if (sheetData == null) return rows;
            foreach (XElement rowElement in sheetData.Elements().Where(delegate(XElement e) { return e.Name.LocalName == "row"; }))
            {
                var row = new List<string>();
                int fallbackColumn = 0;
                foreach (XElement cell in rowElement.Elements().Where(delegate(XElement e) { return e.Name.LocalName == "c"; }))
                {
                    string reference = Attribute(cell, "r");
                    int column = ColumnIndex(reference);
                    if (column < 0) column = fallbackColumn;
                    fallbackColumn = column + 1;
                    if (column >= MaxSheetColumns) continue;
                    while (row.Count <= column) row.Add(string.Empty);
                    row[column] = ReadCell(cell, sharedStrings);
                }
                if (row.Any(delegate(string value) { return !string.IsNullOrWhiteSpace(value); })) rows.Add(row);
            }
            return rows;
        }

        private static int ColumnIndex(string reference)
        {
            if (string.IsNullOrEmpty(reference)) return -1;
            int index = 0, letters = 0;
            foreach (char c in reference)
            {
                if (c >= 'A' && c <= 'Z') { index = index * 26 + (c - 'A' + 1); letters++; if (letters > 3) return -1; }
                else if (c >= 'a' && c <= 'z') { index = index * 26 + (c - 'a' + 1); letters++; if (letters > 3) return -1; }
                else break;
            }
            return letters == 0 ? -1 : index - 1;
        }

        private static string ReadCell(XElement cell, IList<string> sharedStrings)
        {
            string type = Attribute(cell, "t");
            if (string.Equals(type, "inlineStr", StringComparison.OrdinalIgnoreCase))
            {
                XElement inline = cell.Elements().FirstOrDefault(delegate(XElement e) { return e.Name.LocalName == "is"; });
                if (inline == null) return string.Empty;
                var builder = new StringBuilder();
                foreach (XElement text in inline.Descendants().Where(delegate(XElement e) { return e.Name.LocalName == "t" && !e.Ancestors().Any(delegate(XElement a) { return a.Name.LocalName == "rPh"; }); })) builder.Append(text.Value);
                return builder.ToString();
            }
            XElement valueElement = cell.Elements().FirstOrDefault(delegate(XElement e) { return e.Name.LocalName == "v"; });
            if (valueElement == null) return string.Empty;
            if (string.Equals(type, "s", StringComparison.OrdinalIgnoreCase))
            {
                int index;
                if (int.TryParse(valueElement.Value, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index >= 0 && index < sharedStrings.Count) return sharedStrings[index];
                return string.Empty;
            }
            if (string.Equals(type, "b", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "e", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "d", StringComparison.OrdinalIgnoreCase)) return string.Empty;
            return valueElement.Value;
        }
    }
}

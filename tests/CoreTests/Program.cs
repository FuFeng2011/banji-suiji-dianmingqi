using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ClassRollCall.Core;
using ClassRollCall.Services;

namespace CoreTests
{
    internal static class Program
    {
        private static int _checks;

        private static int Main()
        {
            string temp = Path.Combine(Path.GetTempPath(), "ClassRollCallTests-" + Guid.NewGuid().ToString("N"));
            try
            {
                RosterRulesTests();
                RoundAndRandomTests();
                WeightedProbabilityTests();
                StorageTests(temp);
                ImportTests(temp);
                Console.WriteLine("CORE_CHECKS_PASSED=" + _checks);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("CORE_TESTS_FAILED: " + ex);
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static void RosterRulesTests()
        {
            Equal(0, RosterRules.ParseNames(null).Count, "null input");
            Equal(0, RosterRules.ParseNames(" \t\r\n\u3000\r\n").Count, "blank lines");
            var names = RosterRules.ParseNames("\uFEFF 林晚晴 \r\n\r\n顾星辞\n沈青禾\r欧阳\r\n");
            Sequence(new[] { "林晚晴", "顾星辞", "沈青禾", "欧阳" }, names, "mixed line endings, trim and BOM");

            var roster = new List<string> { "Alice" };
            AddResult result = RosterRules.Merge(roster, "alice\nALICE\n bob \nbob\r\nAlice");
            Equal(1, result.AddedCount, "case-insensitive add count");
            Equal(4, result.DuplicateCount, "case-insensitive duplicate count");
            Sequence(new[] { "Alice", "bob" }, roster, "existing spelling kept");
            result = RosterRules.Merge(roster, "BOB\nALICE\n");
            Equal(0, result.AddedCount, "only duplicates added");
            Equal(2, result.DuplicateCount, "only duplicates counted");
            Equal(2, roster.Count, "roster unchanged by duplicates");
            result = RosterRules.Merge(roster, "张三\n李四\n张三\n　王五　\n");
            Equal(3, result.AddedCount, "new names count");
            Equal(1, result.DuplicateCount, "duplicate within one paste");
            Sequence(new[] { "Alice", "bob", "张三", "李四", "王五" }, roster, "merged roster order");

            Sequence(new[] { "张三", "李四", "王五", "赵六", "钱七", "周八" }, RosterRules.ParseNames("张三,李四，王五、赵六\r\n钱七, ，、\n周八"), "newline comma and enumeration comma separators");
            var merged = new List<string> { "张三" };
            AddResult fromNames = RosterRules.MergeNames(merged, new[] { " 李四 ", "", "张三", "李四", "王五" });
            Equal(2, fromNames.AddedCount, "merge names added count");
            Equal(2, fromNames.DuplicateCount, "merge names duplicate count");
            Sequence(new[] { "张三", "李四", "王五" }, merged, "merge names trims and skips blanks");
            Throws<ArgumentNullException>(delegate { RosterRules.MergeNames(null, new string[0]); }, "null roster for names rejected");
            Throws<ArgumentNullException>(delegate { RosterRules.MergeNames(new List<string>(), null); }, "null names rejected");
        }

        private static void RoundAndRandomTests()
        {
            var roster = new List<string> { "甲", "乙", "丙", "丁" };
            var round = new RoundState();
            Equal(0, round.DrawCount, "round begins at zero");
            Equal(0, round.DrawnCount, "no drawn initially");
            Equal(false, round.HasDrawn("乙"), "not drawn yet");
            Candidates(round.GetCandidates(roster, true), roster.ToArray());
            var firstCandidates = round.GetCandidates(roster, true);
            Equal(1, firstCandidates[0].Ordinal, "first candidate ordinal");
            Equal(2, firstCandidates[1].Ordinal, "second candidate ordinal");
            round.Record(round.GetCandidates(roster, true)[1]);
            Equal(1, round.DrawCount, "record increments count");
            Equal(2, round.LastOrdinal, "original roster ordinal recorded");
            Equal("乙", round.LastName, "last name recorded");
            Equal(1, round.DrawnCount, "unique drawn count");
            Equal(true, round.HasDrawn("乙"), "name in drawn set");
            Candidates(round.GetCandidates(roster, true), "甲", "丙", "丁");
            Candidates(round.GetCandidates(roster, false), roster.ToArray());
            Equal(3, round.GetCandidates(roster, true)[1].Ordinal, "ordinal follows current roster including excluded entries");

            // Edits keep the round record. Restoring a drawn name must not make it eligible again.
            var edited = new List<string> { "甲", "丙", "丁" };
            Candidates(round.GetCandidates(edited, true), "甲", "丙", "丁");
            edited.Add("乙");
            Candidates(round.GetCandidates(edited, true), "甲", "丙", "丁");
            round.Record(round.GetCandidates(edited, true)[1]);
            Equal(2, round.DrawCount, "record works with edited roster");
            Equal(2, round.LastOrdinal, "ordinal follows current roster order");
            Equal(2, round.DrawnCount, "second winner recorded");
            edited.Remove("丙");
            Candidates(round.GetCandidates(edited, true), "甲", "丁");
            Equal(2, round.GetCandidates(edited, true)[1].Ordinal, "ordinal is the current roster position");
            edited.Add("丙");
            Candidates(round.GetCandidates(edited, true), "甲", "丁");
            round.Record(round.GetCandidates(edited, true)[1]);
            round.Record(round.GetCandidates(edited, true)[0]);
            Equal(4, round.DrawCount, "each freeze increments the count");
            Equal(4, round.DrawnCount, "four unique names drawn");
            Candidates(round.GetCandidates(edited, true));
            round.Record(round.GetCandidates(edited, false)[0]);
            Equal(5, round.DrawCount, "repeat counts when exclusion is off");
            Equal(4, round.DrawnCount, "repeat does not add a distinct drawn name");
            round.Reset();
            Equal(0, round.DrawCount, "reset count");
            Equal(0, round.DrawnCount, "reset drawn set");
            Equal(null, round.LastName, "reset last name");
            Equal(0, round.LastOrdinal, "reset ordinal");
            Equal(false, round.HasDrawn("乙"), "reset makes prior winner eligible");
            Candidates(round.GetCandidates(edited, true), edited.ToArray());
            Throws<ArgumentNullException>(delegate { round.GetCandidates(null, true); }, "null roster rejected");
            Throws<ArgumentNullException>(delegate { round.Record(null); }, "null candidate rejected");

            Throws<ArgumentNullException>(delegate { round.GetCandidates(null, true); }, "null roster rejected");
            Throws<ArgumentNullException>(delegate { round.Record(null); }, "null candidate rejected");

            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            {
                Throws<ArgumentOutOfRangeException>(delegate { RandomIndexPicker.Next(0, random); }, "zero range rejected");
                Throws<ArgumentOutOfRangeException>(delegate { RandomIndexPicker.Next(-4, random); }, "negative range rejected");
                Throws<ArgumentNullException>(delegate { RandomIndexPicker.Next(2, null); }, "null generator rejected");
                Equal(0, RandomIndexPicker.Next(1, random), "one candidate always index zero");
                foreach (int count in new[] { 2, 3, 7, 33, 257 })
                {
                    var seen = new bool[count];
                    for (int i = 0; i < 12000; i++)
                    {
                        int value = RandomIndexPicker.Next(count, random);
                        if (value < 0 || value >= count) throw new InvalidOperationException("Random index outside range");
                        seen[value] = true;
                    }
                    if (seen.Any(delegate(bool value) { return !value; })) throw new InvalidOperationException("A bucket never occurred for count " + count);
                    _checks++;
                }
            }

            var boundaryTwo = new SequenceGenerator(new uint[] { 0xFFFFFFFEu, 0xFFFFFFFFu, 5u });
            Equal(1, RandomIndexPicker.Next(2, boundaryTwo), "rejected boundary values for range two");
            Equal(3, boundaryTwo.Calls, "two rejected draws then accepted draw");
            var boundaryThree = new SequenceGenerator(new uint[] { 0xFFFFFFFFu, 7u });
            Equal(1, RandomIndexPicker.Next(3, boundaryThree), "rejected boundary value for range three");
            Equal(2, boundaryThree.Calls, "one rejected draw then accepted draw");
            var single = new SequenceGenerator(new uint[0]);
            Equal(0, RandomIndexPicker.Next(1, single), "single candidate needs no random bytes");
            Equal(0, single.Calls, "single candidate consumes no randomness");
        }

        private static void WeightedProbabilityTests()
        {
            Equal(100, WeightRules.DefaultWeight, "default weight equal share");
            Equal(0, WeightRules.Clamp(-30), "negative weights clamp to zero");
            Equal(9999, WeightRules.Clamp(50000), "oversized weights clamp to maximum");
            Equal(321, WeightRules.Clamp(321), "valid weight preserved");
            var weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "甲", 200 }, { "乙", 100 }, { "丙", 100 } };
            Equal(200, WeightRules.ForName(weights, "甲"), "stored weight lookup");
            Equal(100, WeightRules.ForName(weights, "丁"), "missing name uses default");
            var candidates = new List<DrawnCandidate> { new DrawnCandidate("甲", 1), new DrawnCandidate("乙", 2), new DrawnCandidate("丙", 3) };
            var firstBucket = new WeightedSequenceGenerator(new ulong[] { 0, 199 });
            Equal("甲", WeightedPicker.Pick(candidates, weights, firstBucket).Name, "first weight bucket starts at zero");
            Equal("甲", WeightedPicker.Pick(candidates, weights, firstBucket).Name, "first weight bucket ends at weight minus one");
            var secondBucket = new WeightedSequenceGenerator(new ulong[] { 200, 299 });
            Equal("乙", WeightedPicker.Pick(candidates, weights, secondBucket).Name, "second weight bucket starts");
            Equal("乙", WeightedPicker.Pick(candidates, weights, secondBucket).Name, "second weight bucket ends");
            var thirdBucket = new WeightedSequenceGenerator(new ulong[] { 300, 399 });
            Equal("丙", WeightedPicker.Pick(candidates, weights, thirdBucket).Name, "third weight bucket starts");
            Equal("丙", WeightedPicker.Pick(candidates, weights, thirdBucket).Name, "third weight bucket ends");

            var zeroWeights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "甲", 0 }, { "乙", 100 }, { "丙", 200 } };
            var limited = new WeightedSequenceGenerator(new ulong[] { 0, 299 });
            Equal("乙", WeightedPicker.Pick(candidates, zeroWeights, limited).Name, "zero weight is skipped when draw is zero");
            Equal("丙", WeightedPicker.Pick(candidates, zeroWeights, limited).Name, "zero weight receives no range");
            var none = new WeightedSequenceGenerator(new ulong[0]);
            Equal(null, WeightedPicker.Pick(candidates, new Dictionary<string, int> { { "甲", 0 }, { "乙", 0 }, { "丙", 0 } }, none), "all zero weights yields no candidate");
            Equal(0, none.Calls, "all zero weights does not draw randomness");
            Equal(null, WeightedPicker.Pick(new List<DrawnCandidate>(), weights, none), "empty candidates yields none");
            Throws<ArgumentNullException>(delegate { WeightedPicker.Pick(null, weights, none); }, "null weighted candidates rejected");
            Throws<ArgumentNullException>(delegate { WeightedPicker.Pick(candidates, null, none); }, "null weight map rejected");
            Throws<ArgumentNullException>(delegate { WeightedPicker.Pick(candidates, weights, null); }, "null random source rejected");

            // The largest 64-bit values are rejected before reducing the range.
            var boundary = new WeightedSequenceGenerator(new ulong[] { ulong.MaxValue - 1, ulong.MaxValue, 1 });
            var evenOdds = new List<DrawnCandidate> { new DrawnCandidate("甲", 1), new DrawnCandidate("乙", 2) };
            Equal("乙", WeightedPicker.Pick(evenOdds, new Dictionary<string, int> { { "甲", 1 }, { "乙", 1 } }, boundary).Name, "weighted boundary rejection");
            Equal(3, boundary.Calls, "two boundary draws rejected then accepted");
            var single = new WeightedSequenceGenerator(new ulong[0]);
            Equal("甲", WeightedPicker.Pick(candidates, new Dictionary<string, int> { { "甲", 20 }, { "乙", 0 }, { "丙", 0 } }, single).Name, "only positive candidate wins without consuming randomness");
            Equal(0, single.Calls, "single positive candidate consumes no randomness");

            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            {
                var skew = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "甲", 100 }, { "乙", 300 }, { "丙", 0 } };
                int low = 0, high = 0, never = 0;
                const int trials = 80000;
                for (int i = 0; i < trials; i++)
                {
                    string name = WeightedPicker.Pick(candidates, skew, random).Name;
                    if (name == "甲") low++;
                    else if (name == "乙") high++;
                    else never++;
                }
                Equal(0, never, "zero-probability name is never picked");
                Equal(true, low > trials * 0.23 && low < trials * 0.27, "one-quarter probability observed within tolerance: " + low);
                Equal(true, high > trials * 0.73 && high < trials * 0.77, "three-quarter probability observed within tolerance: " + high);

                var equal = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "甲", 100 }, { "乙", 100 }, { "丙", 100 } };
                int firstEqual = 0, secondEqual = 0, thirdEqual = 0;
                const int equalTrials = 120000;
                for (int i = 0; i < equalTrials; i++)
                {
                    string name = WeightedPicker.Pick(candidates, equal, random).Name;
                    if (name == "甲") firstEqual++;
                    else if (name == "乙") secondEqual++;
                    else thirdEqual++;
                }
                Equal(true, firstEqual > equalTrials * 0.315 && firstEqual < equalTrials * 0.352, "equal first share: " + firstEqual);
                Equal(true, secondEqual > equalTrials * 0.315 && secondEqual < equalTrials * 0.352, "equal second share: " + secondEqual);
                Equal(true, thirdEqual > equalTrials * 0.315 && thirdEqual < equalTrials * 0.352, "equal third share: " + thirdEqual);
            }
        }

        private static void StorageTests(string temp)
        {
            Encoding gb = Encoding.GetEncoding("GB18030");
            Encoding utf8 = new UTF8Encoding(false);
            string mainDir = Path.Combine(temp, "main");
            string scratch = Path.Combine(temp, "scratch");
            Directory.CreateDirectory(scratch);
            var store = new AppStore(mainDir);
            Equal(mainDir + "\\roster.txt", store.RosterPath, "roster stays in the local store directory");
            Equal(0, store.LoadRoster().Count, "missing roster is empty");

            string[] original = { "林晚晴", "阿卜杜勒·热合曼", "欧阳长名字测试同学" };
            store.SaveRoster(original);
            byte[] saved = File.ReadAllBytes(store.RosterPath);
            Equal(false, saved.Length >= 3 && saved[0] == 0xEF && saved[1] == 0xBB && saved[2] == 0xBF, "saved roster is UTF-8 without BOM");
            Sequence(original, store.LoadRoster(), "saved roster round trip");
            store.SaveRoster(new[] { "顾星辞", "沈青禾" });
            Sequence(new[] { "顾星辞", "沈青禾" }, store.LoadRoster(), "existing roster replaced atomically");
            Equal(0, Directory.GetFiles(mainDir, ".tmp-*").Length, "replace leaves no temporary file");
            store.SaveRoster(new string[0]);
            Equal(0, store.LoadRoster().Count, "empty roster round trip");

            // Legacy and common Windows text encodings, without needing to change system settings.
            string samples = "林晚晴\r\n顾星辞\r\n";
            string utf8Path = Path.Combine(scratch, "utf8.txt");
            File.WriteAllText(utf8Path, samples, utf8);
            Equal(samples, AppStore.ReadTextFile(utf8Path), "strict UTF-8 without BOM");
            string bomPath = Path.Combine(scratch, "utf8-bom.txt");
            File.WriteAllText(bomPath, samples, new UTF8Encoding(true));
            Equal(samples, AppStore.ReadTextFile(bomPath), "UTF-8 with BOM");
            string gbPath = Path.Combine(scratch, "gb.txt");
            File.WriteAllBytes(gbPath, gb.GetBytes(samples));
            Equal(samples, AppStore.ReadTextFile(gbPath), "GB18030 fallback for invalid UTF-8");
            string lePath = Path.Combine(scratch, "utf16le.txt");
            File.WriteAllBytes(lePath, Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(samples)).ToArray());
            Equal(samples, AppStore.ReadTextFile(lePath), "UTF-16 little endian with BOM");
            string bePath = Path.Combine(scratch, "utf16be.txt");
            File.WriteAllBytes(bePath, Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(samples)).ToArray());
            Equal(samples, AppStore.ReadTextFile(bePath), "UTF-16 big endian with BOM");

            string legacyDir = Path.Combine(temp, "legacy");
            Directory.CreateDirectory(legacyDir);
            var legacy = new AppStore(legacyDir);
            File.WriteAllText(legacy.RosterPath, samples, gb);
            Sequence(new[] { "林晚晴", "顾星辞" }, legacy.LoadRoster(), "legacy roster loads directly");
            Equal(1, Directory.GetFiles(legacyDir).Length, "loading a legacy roster does not write to its folder");

            // A malformed BOM file is still readable, with replacement rather than an exception.
            byte[] damaged = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(utf8.GetBytes("林晚晴")).Concat(new byte[] { 0xFF, 0x0A }).ToArray();
            string damagedPath = Path.Combine(temp, "damaged.txt");
            File.WriteAllBytes(damagedPath, damaged);
            string damagedText = AppStore.ReadTextFile(damagedPath);
            Equal(true, damagedText.StartsWith("林晚晴"), "damaged UTF-8 BOM keeps readable prefix");
            Equal(true, damagedText.Contains('\uFFFD'), "invalid UTF-8 byte becomes replacement character");
            var damagedStore = new AppStore(Path.Combine(temp, "damaged-store"));
            Directory.CreateDirectory(damagedStore.RosterPath.Substring(0, damagedStore.RosterPath.LastIndexOf('\\')));
            File.Copy(damagedPath, damagedStore.RosterPath);
            var damagedNames = damagedStore.LoadRoster();
            Equal(true, damagedNames.Count > 0 && damagedNames[0].StartsWith("林晚晴"), "damaged roster does not abort loading");
            string weightDir = Path.Combine(temp, "weights");
            var weightStore = new AppStore(weightDir);
            Equal(0, weightStore.LoadWeights().Count, "missing weights are equal default");
            weightStore.SaveWeights(new Dictionary<string, int> { { "林晚晴", 250 }, { "阿卜杜勒·热合曼", 0 }, { "欧阳长", 9999 } });
            Equal(true, File.Exists(weightStore.WeightsPath), "weights saved locally");
            var loadedWeights = weightStore.LoadWeights();
            Equal(3, loadedWeights.Count, "three weights round trip");
            Equal(250, loadedWeights["林晚晴"], "boosted weight round trip");
            Equal(0, loadedWeights["阿卜杜勒·热合曼"], "zero weight round trip");
            Equal(9999, loadedWeights["欧阳长"], "maximum weight round trip");
            Equal(false, File.ReadAllText(weightStore.WeightsPath, utf8).Contains("林晚晴"), "weights file uses encoded names");
            Equal(0, Directory.GetFiles(weightDir, ".tmp-*").Length, "weights save leaves no temporary file");
            weightStore.SaveWeights(new Dictionary<string, int> { { "测试", 50000 }, { "反向", -9 } });
            loadedWeights = weightStore.LoadWeights();
            Equal(9999, loadedWeights["测试"], "out of range high weight clamped on save");
            Equal(0, loadedWeights["反向"], "out of range low weight clamped on save");
            string EncodeName(string name) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(name)); }
            File.WriteAllText(weightStore.WeightsPath, "garbage\nnot-base64\t5\n" + EncodeName("保留") + "\t42\n" + EncodeName("负数") + "\t-1\n" + EncodeName("过大") + "\t10000\n" + EncodeName("文字") + "\tabc\n", utf8);
            loadedWeights = weightStore.LoadWeights();
            Equal(1, loadedWeights.Count, "invalid weight rows ignored");
            Equal(42, loadedWeights["保留"], "valid weight row kept beside invalid rows");
            weightStore.SaveWeights(new Dictionary<string, int>());
            Equal(0, weightStore.LoadWeights().Count, "empty weight map round trip");
            string blockedWeightsDir = Path.Combine(temp, "blocked-weights");
            var blockedWeights = new AppStore(blockedWeightsDir);
            Directory.CreateDirectory(Path.Combine(blockedWeightsDir, "weights.txt"));
            bool weightFailure = false;
            try { blockedWeights.SaveWeights(new Dictionary<string, int> { { "测试", 100 } }); }
            catch (IOException ex) { weightFailure = AppStore.IsStorageException(ex); }
            Equal(true, weightFailure, "occupied weights path reports storage failure");
            Equal(0, Directory.GetFiles(blockedWeightsDir, ".tmp-*").Length, "failed weights save cleans temporary file");

            string blockedDir = Path.Combine(temp, "blocked");
            var blockedStore = new AppStore(blockedDir);
            Directory.CreateDirectory(Path.Combine(blockedDir, "roster.txt"));
            bool blocked = false;
            try { blockedStore.SaveRoster(new[] { "未保存同学" }); }
            catch (IOException ex) { blocked = AppStore.IsStorageException(ex); }
            Equal(true, blocked, "occupied save location reports a storage failure");
            Equal(0, Directory.GetFiles(blockedDir, ".tmp-*").Length, "failed save removes its temporary file");
            bool missing = false;
            try { AppStore.ReadTextFile(Path.Combine(temp, "not-found.txt")); }
            catch (FileNotFoundException ex) { missing = AppStore.IsStorageException(ex); }
            Equal(true, missing, "missing import file reports a storage failure");
            Equal(true, AppStore.IsStorageException(new UnauthorizedAccessException()), "permission failure classified as storage");
            Equal(false, AppStore.IsStorageException(new InvalidOperationException()), "programming error not hidden as storage failure");
        }

        private static void ImportTests(string temp)
        {
            string dir = Path.Combine(temp, "import");
            Directory.CreateDirectory(dir);
            var utf8 = new UTF8Encoding(false);

            string txtPath = Path.Combine(dir, "名单.txt");
            File.WriteAllText(txtPath, "姓名\r\n张三、李四\r\n王五,赵六，钱七\r\n", utf8);
            Sequence(new[] { "张三", "李四", "王五", "赵六", "钱七" }, RosterImport.ReadNames(txtPath), "txt recognizes mixed separators and skips header");

            string csvPath = Path.Combine(dir, "students.csv");
            File.WriteAllText(csvPath, "三年二班学生名单,,,\r\n序号,姓名,学号,性别\r\n1,张三,2026001,男\r\n2,李四,2026002,女\r\n3,\"王 五\",2026003,男\r\n4,赵六,2026004,男\r\n", utf8);
            Sequence(new[] { "张三", "李四", "王 五", "赵六" }, RosterImport.ReadNames(csvPath), "csv finds header name column automatically");

            string csvRow = Path.Combine(dir, "one-row.csv");
            File.WriteAllText(csvRow, "张三,李四,王五\r\n", utf8);
            Sequence(new[] { "张三", "李四", "王五" }, RosterImport.ReadNames(csvRow), "csv single row of names");

            string csvPlain = Path.Combine(dir, "plain.csv");
            File.WriteAllText(csvPlain, "张三\r\n李四\r\n王五\r\n", utf8);
            Sequence(new[] { "张三", "李四", "王五" }, RosterImport.ReadNames(csvPlain), "csv single name column without header");

            string csvQuoted = Path.Combine(dir, "quoted.csv");
            File.WriteAllText(csvQuoted, "\"张三,李四\"\r\n王五\r\n", utf8);
            Sequence(new[] { "张三", "李四", "王五" }, RosterImport.ReadNames(csvQuoted), "csv quoted field with multiple names");

            string tsvPath = Path.Combine(dir, "名单.tsv");
            File.WriteAllText(tsvPath, "姓名\t学号\r\n钱七\t007\r\n孙八\t008\r\n", utf8);
            Sequence(new[] { "钱七", "孙八" }, RosterImport.ReadNames(tsvPath), "tsv finds name column");

            string emptyCsv = Path.Combine(dir, "empty.csv");
            File.WriteAllText(emptyCsv, "序号,学号\r\n1,2026001\r\n", utf8);
            Equal(0, RosterImport.ReadNames(emptyCsv).Count, "csv with only numbers has no names");

            string shared = BuildSharedStrings("三年二班学生名单", "序号", "姓名", "学号", "性别", "张三", "李四", "赵六");
            string sheet1 = @"<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main""><sheetData>
<row r=""1""><c r=""A1"" t=""s""><v>0</v></c></row>
<row r=""2""><c r=""A2"" t=""s""><v>1</v></c><c r=""B2"" t=""s""><v>2</v></c><c r=""C2"" t=""s""><v>3</v></c><c r=""D2"" t=""s""><v>4</v></c></row>
<row r=""3""><c r=""A3""><v>1</v></c><c r=""B3"" t=""s""><v>5</v></c><c r=""C3""><v>2026001</v></c></row>
<row r=""4""><c r=""A4""><v>2</v></c><c r=""B4"" t=""s""><v>6</v></c><c r=""C4""><v>2026002</v></c></row>
<row r=""5""><c r=""A5""><v>3</v></c><c r=""B5"" t=""inlineStr""><is><t>王五</t></is></c><c r=""C5""><v>2026003</v></c></row>
<row r=""6""><c r=""A6""><v>4</v></c><c r=""B6"" t=""str""><v>赵六</v></c><c r=""C6""><v>2026004</v></c></row>
<row r=""7""><c r=""A7"" t=""s""><v>3</v></c><c r=""B7"" t=""s""><v>2</v></c><c r=""C7"" t=""s""><v>4</v></c></row>
</sheetData></worksheet>";
            string xlsxPath = Path.Combine(dir, "名单.xlsx");
            CreateXlsx(xlsxPath, new[] { "学生名单" }, new[] { sheet1 }, shared);
            Sequence(new[] { "张三", "李四", "王五", "赵六" }, RosterImport.ReadNames(xlsxPath), "xlsx uses shared inline and formula-string cells below name header");

            string cover = @"<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main""><sheetData><row r=""1""><c r=""A1"" t=""inlineStr""><is><t>三年二班学生名单</t></is></c></row></sheetData></worksheet>";
            string roster = @"<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main""><sheetData><row r=""1""><c r=""A1"" t=""inlineStr""><is><t>周七</t></is></c></row><row r=""2""><c r=""A2"" t=""inlineStr""><is><t>吴八</t></is></c></row></sheetData></worksheet>";
            string multiPath = Path.Combine(dir, "multi-sheet.xlsx");
            CreateXlsx(multiPath, new[] { "封面", "名单" }, new[] { cover, roster }, null);
            Sequence(new[] { "周七", "吴八" }, RosterImport.ReadNames(multiPath), "xlsx skips title-only cover and reads next sheet");

            string invalidXlsx = Path.Combine(dir, "broken.xlsx");
            File.WriteAllText(invalidXlsx, "这不是一个真正的工作簿", utf8);
            bool invalidCaught = false;
            try { RosterImport.ReadNames(invalidXlsx); }
            catch (RosterImportException ex) { invalidCaught = ex.Message.Contains("xlsx"); }
            Equal(true, invalidCaught, "damaged xlsx gives a Chinese explanation");

            bool typeCaught = false;
            try { RosterImport.ReadNames(Path.Combine(dir, "old.xls")); }
            catch (RosterImportException ex) { typeCaught = ex.Message.Contains("xlsx"); }
            Equal(true, typeCaught, "unsupported legacy spreadsheet type is rejected clearly");

            bool missingCaught = false;
            try { RosterImport.ReadNames(Path.Combine(dir, "missing.txt")); }
            catch (FileNotFoundException) { missingCaught = true; }
            Equal(true, missingCaught, "missing text file remains an IO failure");

            var target = new List<string>();
            AddResult imported = RosterRules.MergeNames(target, RosterImport.ReadNames(xlsxPath));
            Equal(4, imported.AddedCount, "xlsx names merge into roster");
            AddResult again = RosterRules.MergeNames(target, RosterImport.ReadNames(xlsxPath));
            Equal(0, again.AddedCount + 0, "reimport adds no duplicate names");
            Equal(4, again.DuplicateCount, "reimport counts duplicates");
        }

        private static string BuildSharedStrings(params string[] values)
        {
            var builder = new StringBuilder();
            builder.Append(@"<sst xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" count=""").Append(values.Length).Append(@""" uniqueCount=""").Append(values.Length).Append(@""">");
            foreach (string value in values) builder.Append("<si><t>").Append(value).Append("</t></si>");
            builder.Append("</sst>");
            return builder.ToString();
        }

        private static void CreateXlsx(string path, string[] sheetNames, string[] sheets, string sharedStrings)
        {
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var workbook = new StringBuilder();
                workbook.Append(@"<workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships""><sheets>");
                var rels = new StringBuilder();
                rels.Append(@"<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">");
                for (int i = 0; i < sheets.Length; i++)
                {
                    string id = "rId" + (i + 1);
                    workbook.Append("<sheet name=\"").Append(sheetNames[i]).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"").Append(id).Append("\"/>");
                    rels.Append(@"<Relationship Id=""").Append(id).Append(@""" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet").Append(i + 1).Append(@".xml""/>");
                    WriteZipEntry(archive, "xl/worksheets/sheet" + (i + 1) + ".xml", sheets[i]);
                }
                workbook.Append("</sheets></workbook>");
                rels.Append("</Relationships>");
                WriteZipEntry(archive, "xl/workbook.xml", workbook.ToString());
                WriteZipEntry(archive, "xl/_rels/workbook.xml.rels", rels.ToString());
                if (sharedStrings != null) WriteZipEntry(archive, "xl/sharedStrings.xml", sharedStrings);
            }
        }

        private static void WriteZipEntry(ZipArchive archive, string name, string text)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false))) writer.Write(text);
        }

        private static void Candidates(IList<DrawnCandidate> actual, params string[] expected)
        {
            Equal(string.Join("|", expected), string.Join("|", actual.Select(delegate(DrawnCandidate c) { return c.Name; })), "candidate names");
        }

        private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string label)
        {
            if (!expected.SequenceEqual(actual)) throw new InvalidOperationException(label + ": expected " + string.Join(",", expected) + " actual " + string.Join(",", actual));
            _checks++;
        }

        private static void Equal<T>(T expected, T actual, string label)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException(label + ": expected " + expected + " actual " + actual);
            _checks++;
        }

        private static void Throws<T>(Action action, string label) where T : Exception
        {
            try { action(); }
            catch (T) { _checks++; return; }
            throw new InvalidOperationException(label + ": expected " + typeof(T).Name);
        }

        private sealed class WeightedSequenceGenerator : RandomNumberGenerator
        {
            private readonly Queue<ulong> _values;
            public int Calls { get; private set; }
            public WeightedSequenceGenerator(IEnumerable<ulong> values) { _values = new Queue<ulong>(values); }
            public override void GetBytes(byte[] data)
            {
                if (data == null || data.Length != 8) throw new InvalidOperationException("Expected one 64-bit request");
                if (_values.Count == 0) throw new InvalidOperationException("Generator consumed more values than expected");
                ulong value = _values.Dequeue();
                Calls++;
                for (int i = 0; i < 8; i++) data[i] = (byte)(value >> (8 * i));
            }
        }

        private sealed class SequenceGenerator : RandomNumberGenerator
        {
            private readonly Queue<uint> _values;
            public int Calls { get; private set; }
            public SequenceGenerator(IEnumerable<uint> values) { _values = new Queue<uint>(values); }
            public override void GetBytes(byte[] data)
            {
                if (data == null || data.Length != 4) throw new InvalidOperationException("Expected one 32-bit request");
                if (_values.Count == 0) throw new InvalidOperationException("Generator consumed more values than expected");
                uint value = _values.Dequeue();
                Calls++;
                data[0] = (byte)value;
                data[1] = (byte)(value >> 8);
                data[2] = (byte)(value >> 16);
                data[3] = (byte)(value >> 24);
            }
        }
    }
}
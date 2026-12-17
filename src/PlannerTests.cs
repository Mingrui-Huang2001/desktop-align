using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopAlign {
    // Pure synthetic tests: no desktop, display, registry, or filesystem mutation.
    public static class PlannerTests {
        public static string Run() {
            var passed = new List<string>();
            RunCase(passed, "laptop 3072x1824 at 200%", () => {
                var s = Fixture(0, 0, 3072, 1824, 192, 152, 176, 64, true);
                AssertPlan(s, LayoutPlanner.Build(s, new LayoutRules()));
            });
            RunCase(passed, "desktop 1920x1032 at 100%", () => {
                var s = Standard();
                AssertPlan(s, LayoutPlanner.Build(s, new LayoutRules()));
            });
            RunCase(passed, "five work entries form one compact centered row", () => {
                var s=Standard();
                s.Items.RemoveAll(x=>x.Name=="Schedule.pdf");
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                AssertWorkRow(s,p,new[]{"Research","Projects","Courses","Music","LabReport"});
            });
            RunCase(passed, "ten work entries preserve preferred order and append new entries", () => {
                var s=Standard();
                s.Items.RemoveAll(x=>x.Name=="Schedule.pdf");
                foreach(string name in new[]{"project z","project b","project a","project d","project c"})
                    s.Items.Add(WorkItem(name,name+".lnk",false));
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                AssertWorkRow(s,p,new[]{"Research","Projects","Courses","Music","LabReport","project a","project b","project c","project d","project z"});
            });
            RunCase(passed, "current original grid centers six entries without extra gaps", () => {
                var s=Fixture(0,0,2560,1368,144,115,123,48,true);
                s.GridOffset=new IntPoint(33,2);
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                AssertWorkRow(s,p,new LayoutRules().Work);
                Require(PositionFor(s,p,"Schedule.pdf").X==953,"Current user grid should begin its six work entries at x953.");
            });
            RunCase(passed, "175 percent real grid keeps all six work entries on the first row", () => {
                var s=Fixture(0,0,2560,1356,168,133,145,56,true);
                s.GridOffset=new IntPoint(38,2);
                // Reproduce the observed delayed-snap symptom: the course entry is on row two.
                s.Items.First(x=>x.Name=="Courses").Position=new IntPoint(1235,147);
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                AssertWorkRow(s,p,new LayoutRules().Work);
                Require(p.Columns==19 && p.Rows==9,"175 percent grid capacity was calculated using stale 150 percent metrics.");
                Require(PositionFor(s,p,"Schedule.pdf").X==969,"The six-entry row should start at the 175 percent grid's x969 column.");
                Require(PositionFor(s,p,"Courses").X==1368 && PositionFor(s,p,"Courses").Y==2,"The course shortcut did not return to the top row's fourth grid cell.");
                Require(PositionFor(s,p,"LabReport").X==1634,"The sixth entry does not occupy the last consecutive grid cell.");
                Require(PositionFor(s,p,"Microsoft Edge").X==2432,"The right group did not use the current display's last grid column.");
                Require(PositionFor(s,p,"Recycle Bin").Y==1162,"The bottom anchor did not use the current display's last full grid row.");
            });
            RunCase(passed, "175 percent real grid centers ten consecutive work entries", () => {
                var s=Fixture(0,0,2560,1356,168,133,145,56,true);
                s.GridOffset=new IntPoint(38,2);
                foreach(string name in new[]{"project d","project b","project c","project a"})
                    s.Items.Add(WorkItem(name,name+".lnk",false));
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                AssertWorkRow(s,p,new LayoutRules().Work.Concat(new[]{"project a","project b","project c","project d"}).ToArray());
                Require(PositionFor(s,p,"Schedule.pdf").X==703 && PositionFor(s,p,"project d").X==1900,"The ten-entry row did not span the expected 175 percent grid columns.");
            });
            RunCase(passed, "stale 150 percent shell metrics convert once to 175 percent", () => {
                var raw=new IntPoint(114,124);
                var metrics=DesktopGridMetrics.FromView(raw,32,144,168,168);
                Require(metrics.Spacing.X==133 && metrics.Spacing.Y==145,"Stale shell spacing was not converted to the current monitor DPI.");
                Require(metrics.IconSize==56,"Icon size used the stale window DPI instead of the current monitor DPI.");
                Require(metrics.GridOffset.X==38 && metrics.GridOffset.Y==2,"The fallback grid offset does not fit the current monitor metrics.");
                Require(raw.X==114 && raw.Y==124,"Metric conversion mutated the captured raw spacing.");
            });
            RunCase(passed, "matching 175 percent shell and monitor DPI preserve spacing", () => {
                var metrics=DesktopGridMetrics.FromView(new IntPoint(133,145),32,168,168,168);
                Require(metrics.Spacing.X==133 && metrics.Spacing.Y==145 && metrics.IconSize==56,"Already-current metrics were scaled a second time.");
            });
            RunCase(passed, "175 to 150 percent DPI conversion is reversible without double scaling", () => {
                var metrics=DesktopGridMetrics.FromView(new IntPoint(133,145),32,168,144,144);
                Require(metrics.Spacing.X==114 && metrics.Spacing.Y==124 && metrics.IconSize==48,"Returning to 150 percent did not use the raw shell DPI as the source.");
                var stable=DesktopGridMetrics.FromView(metrics.Spacing,32,144,144,144);
                Require(stable.Spacing.X==114 && stable.Spacing.Y==124 && stable.IconSize==48,"Fresh metrics were scaled again after returning to 150 percent.");
            });
            RunCase(passed, "fixed groups and shell icons take priority over work detection", () => {
                var s=Standard();
                var baseline=LayoutPlanner.Build(s,new LayoutRules());
                string[] fixedNames={"This PC","Recycle Bin","Downloads","NetUtils","Dev","office","model","social","tools","media","Microsoft Edge","net","ChatGPT","FocusTimer","align"};
                foreach(var item in s.Items.Where(x=>fixedNames.Contains(x.Name))) item.IsWorkShortcut=true;
                var rules=new LayoutRules();
                rules.Work=new[]{"align","net","Downloads","@computer","@recycle"}.Concat(rules.Work).ToArray();
                var p=LayoutPlanner.Build(s,rules);
                AssertPlan(s,p);
                Require(p.WorkCount==6,"A fixed group was reclassified as work.");
                foreach(string name in fixedNames)
                    Require(SamePoint(PositionFor(s,baseline,name),PositionFor(s,p,name)),"Work detection moved a fixed group.");
                s.Items.Add(WorkItem("net","net.lnk",true));
                p=LayoutPlanner.Build(s,rules);
                AssertPlan(s,p);
                Require(p.WorkCount==6,"A duplicate fixed name was reclassified as work.");
                Require(p.TemporaryCount==baseline.TemporaryCount+1,"A duplicate fixed name should remain pending.");
            });
            RunCase(passed, "dynamic work sorting is stable for duplicate names", () => {
                var s=Standard();
                s.Items.Add(WorkItem("project beta","project beta.lnk",false));
                s.Items.Add(WorkItem("project alpha","project alpha.lnk",false));
                s.Items.Add(WorkItem("project alpha","project alpha.lnk",true));
                var first=LayoutPlanner.Build(s,new LayoutRules());
                s.Items.Reverse();
                var second=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,second);
                Require(first.WorkCount==9,"Detected work entries were not added.");
                foreach(var x in first.Placements)
                    Require(SamePoint(x,second.Placements.First(y=>y.Id==x.Id)),"Input order changed the detected work row.");
                var appended=s.Items.Where(x=>x.IsWorkShortcut).OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
                for(int i=1;i<appended.Length;i++)
                    Require(second.Placements.First(x=>x.Id==appended[i].Id).X-second.Placements.First(x=>x.Id==appended[i-1].Id).X==s.Spacing.X,"Detected work ordering is not stable by name and identity.");
            });
            RunCase(passed, "temporary applications and raw files stay outside work row", () => {
                var s=Standard();
                s.Items.Add(Item("new application","new application.lnk",false));
                s.Items.Add(Item("raw report.pdf","raw report.pdf",false));
                s.Items.Add(WorkItem("report shortcut","report shortcut.lnk",false));
                var p=LayoutPlanner.Build(s,new LayoutRules());
                AssertPlan(s,p);
                Require(p.WorkCount==7 && p.TemporaryCount==3,"Temporary files or applications were classified as work.");
                Require(PositionFor(s,p,"new application").Y>PositionFor(s,p,"report shortcut").Y,"A temporary application joined the work row.");
                Require(PositionFor(s,p,"raw report.pdf").Y>PositionFor(s,p,"report shortcut").Y,"A raw document joined the work row.");
            });
            RunCase(passed, "negative primary coordinates with other displays", () => {
                var s = Fixture(-1920, -240, 1920, 1032, 96, 76, 88, 32, true);
                AddSecondary(s, 0, 0, 2560, 1440);
                var p = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, p);
                Require(p.Placements.All(x => x.X < 0), "An icon escaped the negative-coordinate primary screen.");
            });
            RunCase(passed, "offset primary and secondary screens on both sides", () => {
                var s = Fixture(2560, 360, 1920, 1032, 96, 76, 88, 32, true);
                AddSecondary(s, 0, 0, 2560, 1440);
                AddSecondary(s, 4480, -100, 1920, 1080);
                s.ViewOrigin = new IntPoint(0, -100);
                AssertPlan(s, LayoutPlanner.Build(s, new LayoutRules()));
            });
            RunCase(passed, "short screen wraps categories into columns", () => {
                var s = Fixture(0, 0, 1280, 400, 96, 76, 88, 32, true);
                var p = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, p);
                var office = PositionFor(s, p, "office");
                var si = PositionFor(s, p, "Dev");
                Require(office.X > si.X && office.Y < si.Y, "Categories did not wrap on a short screen.");
            });
            RunCase(passed, "100 new icons preserve fixed groups", () => {
                var s = Fixture(0, 0, 3072, 1824, 192, 152, 176, 64, true);
                var baseline = LayoutPlanner.Build(s, new LayoutRules());
                var fixedIds = s.Items.Where(x => x.Name != "notes.pdf").Select(x => x.Id).ToList();
                for (int i = 0; i < 100; ++i) s.Items.Add(Item("new app " + i.ToString("000"), "new app " + i.ToString("000") + ".lnk", false));
                var expanded = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, expanded);
                foreach (string id in fixedIds) Require(SamePoint(baseline.Placements.First(x => x.Id == id), expanded.Placements.First(x => x.Id == id)), "A fixed group moved when new icons were added.");
                Require(expanded.TemporaryCount == baseline.TemporaryCount + 100, "New icons were not accounted for.");
            });
            RunCase(passed, "five columns and four rows reject an obstructed work row", () => {
                var s=Fixture(0,0,380,360,96,76,88,32,true);
                s.Items.RemoveAll(x=>x.Name=="notes.pdf" || x.Name=="Music");
                ExpectWorkRejected(()=>LayoutPlanner.Build(s,new LayoutRules()));
                Require(s.Items.All(x=>x.Position.X==17 && x.Position.Y==23),"Rejected work planning moved a desktop item.");
            });
            RunCase(passed, "work row overflow never wraps or uses a secondary display", () => {
                var s=Fixture(0,0,760,1032,96,76,88,32,true);
                AddSecondary(s,760,0,7680,4320);
                for(int i=0;i<5;i++) s.Items.Add(WorkItem("extra project "+i,"extra project "+i+".lnk",false));
                ExpectWorkRejected(()=>LayoutPlanner.Build(s,new LayoutRules()));
                Require(s.Items.All(x=>x.Position.X==17 && x.Position.Y==23),"A rejected overflowing work row mutated the input.");
            });
            RunCase(passed, "duplicate display names preserve distinct identities", () => {
                var s = Standard();
                s.Items.Add(Item("same name", "same name.lnk", false));
                s.Items.Add(Item("same name", "same name.lnk", true));
                var first = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, first);
                s.Items.Reverse();
                var second = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, second);
                foreach (var x in first.Placements) Require(SamePoint(x, second.Placements.First(y => y.Id == x.Id)), "Input enumeration order changed a stable layout.");
                var duplicateIds = s.Items.Where(x => x.Name == "same name").Select(x => x.Id).ToArray();
                Require(duplicateIds.Length == 2 && duplicateIds[0] != duplicateIds[1], "Duplicate-name test did not create two identities.");
                Require(!SamePoint(first.Placements.First(x => x.Id == duplicateIds[0]), first.Placements.First(x => x.Id == duplicateIds[1])), "Same-name items collided.");
            });
            RunCase(passed, "missing work entries compact while fixed anchors stay put", () => {
                var s = Standard();
                var before = LayoutPlanner.Build(s, new LayoutRules());
                s.Items.RemoveAll(x => x.Name == "Dev" || x.Name == "NetUtils" || x.Name == "Research" || x.Name == "Microsoft Edge");
                var after = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, after);
                foreach (string name in new[] { "office", "model", "media", "net", "ChatGPT", "align" })
                    Require(SamePoint(PositionFor(s, before, name), PositionFor(s, after, name)), "A surviving anchor shifted after another item was removed.");
                AssertWorkRow(s,after,new[]{"Schedule.pdf","Projects","Courses","Music","LabReport"});
            });
            RunCase(passed, "full primary capacity fits without overlap", () => {
                var s = Fixture(0, 0, 1920, 1032, 96, 76, 88, 32, false);
                int capacity = LayoutPlanner.Build(s, new LayoutRules()).Columns * LayoutPlanner.Build(s, new LayoutRules()).Rows;
                for (int i = 0; i < capacity; ++i) s.Items.Add(Item("temporary " + i.ToString("0000"), "temporary " + i.ToString("0000") + ".txt", false));
                var p = LayoutPlanner.Build(s, new LayoutRules());
                AssertPlan(s, p);
                Require(p.Placements.Count == capacity, "The primary's final available cell was lost.");
            });
            RunCase(passed, "overflow rejects without mutating input", () => {
                var s = Fixture(0, 0, 1920, 1032, 96, 76, 88, 32, false);
                AddSecondary(s, 1920, 0, 7680, 4320);
                var empty = LayoutPlanner.Build(s, new LayoutRules());
                int count = empty.Columns * empty.Rows + 1;
                for (int i = 0; i < count; ++i) s.Items.Add(Item("overflow " + i.ToString("0000"), "overflow " + i.ToString("0000") + ".txt", false));
                ExpectRejected(() => LayoutPlanner.Build(s, new LayoutRules()), "Overflow was accepted because a secondary monitor had spare room.");
                Require(s.Items.Count == count && s.Items.All(x => x.Position.X == 17 && x.Position.Y == 23), "Planning mutated an input item.");
            });
            RunCase(passed, "insufficient narrow space rejects", () => {
                var s = Fixture(0, 0, 320, 400, 96, 76, 88, 32, true);
                ExpectRejected(() => LayoutPlanner.Build(s, new LayoutRules()), "A screen narrower than the supported group arrangement was accepted.");
            });
            RunCase(passed, "duplicate stable identity rejects", () => {
                var s = Standard();
                s.Items.Add(Item("same identity", "duplicate.lnk", false));
                s.Items.Add(Item("same identity", "duplicate.lnk", false));
                ExpectRejected(() => LayoutPlanner.Build(s, new LayoutRules()), "Duplicate stable identities were accepted.");
            });
            RunCase(passed, "150 percent DPI with nonzero taskbar inset", () => {
                var s = Fixture(60, 42, 2500, 1350, 144, 114, 132, 48, true);
                s.Primary.Bounds = new IntRect { Left = 0, Top = 0, Right = 2560, Bottom = 1440 };
                AssertPlan(s, LayoutPlanner.Build(s, new LayoutRules()));
            });
            RunCase(passed, "shortcut target classifier separates work from application targets", () => {
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Projects\current",true),"A folder shortcut was excluded.");
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Projects\Vue.js",true),"A folder with a program-like suffix was excluded.");
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Reports\draft.docx",false),"A document shortcut was excluded.");
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Reports\paper.pdf",false),"A PDF shortcut was excluded.");
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Assets\figure.png",false),"An image shortcut was excluded.");
                Require(DesktopShortcutClassifier.IsWorkTarget(@"C:\Music\recording.wav",false),"An audio shortcut was excluded.");
                Require(!DesktopShortcutClassifier.IsWorkTarget(@"C:\Apps\editor.exe",false),"An application target was included.");
                Require(!DesktopShortcutClassifier.IsWorkTarget(@"C:\Scripts\task.ps1",false),"A script target was included.");
                Require(!DesktopShortcutClassifier.IsWorkTarget("https://example.org/project",false),"A web protocol target was included.");
                Require(!DesktopShortcutClassifier.IsWorkTarget("",false),"An empty shortcut target was included.");
            });
            return "Passed " + passed.Count + " pure layout tests: " + String.Join("; ", passed.ToArray());
        }

        private static void RunCase(List<string> passed, string name, Action test) {
            try { test(); passed.Add(name); }
            catch (Exception ex) { throw new InvalidOperationException("Planner test failed: " + name + ". " + ex.Message, ex); }
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void ExpectRejected(Action action, string message) {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }
        private static void ExpectWorkRejected(Action action) {
            try { action(); }
            catch(InvalidOperationException ex) {
                Require(ex.Message.Contains("工作入口") && ex.Message.Contains("一行"),"Work overflow did not provide a clear single-row capacity message.");
                return;
            }
            throw new InvalidOperationException("An obstructed or overflowing work row was accepted.");
        }
        private static void AssertWorkRow(DesktopSnapshot s,LayoutPlan p,string[] names) {
            Require(p.WorkCount==names.Length,"Work entry count differs from the expected row.");
            var positions=names.Select(name=>PositionFor(s,p,name)).ToArray();
            int top=s.Primary.WorkArea.Top+(s.GridOffset==null?Math.Max(1,(int)s.Primary.DpiY/96):s.GridOffset.Y);
            Require(positions.All(x=>x.Y==top),"Work entries did not remain on one top row.");
            for(int i=1;i<positions.Length;i++) Require(positions[i].X-positions[i-1].X==s.Spacing.X,"The work row contains a gap or incorrect order.");
            double center=(positions[0].X+positions[positions.Length-1].X+s.IconSize)/2.0;
            double expected=(s.Primary.WorkArea.Left+s.Primary.WorkArea.Right)/2.0;
            Require(Math.Abs(center-expected)<=s.Spacing.X/2.0+0.001,"The work row is not centered to within half a grid cell.");
        }
        private static bool SamePoint(DesktopPlacement a, DesktopPlacement b) { return a.X == b.X && a.Y == b.Y; }
        private static DesktopPlacement PositionFor(DesktopSnapshot s, LayoutPlan p, string name) {
            return p.Placements.First(x => x.Id == s.Items.First(y => y.Name == name).Id);
        }
        private static void AssertPlan(DesktopSnapshot s, LayoutPlan p) {
            Require(p.Placements.Count == s.Items.Count, "Plan omitted desktop items.");
            Require(new HashSet<string>(p.Placements.Select(x => x.Id), StringComparer.Ordinal).SetEquals(s.Items.Select(x => x.Id)), "Plan contains missing or foreign identities.");
            Require(p.Placements.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == p.Placements.Count, "Plan duplicates an identity.");
            var a = s.Primary.WorkArea;
            for (int i = 0; i < p.Placements.Count; ++i) {
                var x = p.Placements[i];
                Require(x.X >= a.Left && x.Y >= a.Top && (long)x.X + s.IconSize <= a.Right && (long)x.Y + s.IconSize <= a.Bottom, "An icon or part of it escaped the primary work area.");
                for (int j = i + 1; j < p.Placements.Count; ++j) {
                    var y = p.Placements[j];
                    bool overlap = x.X < (long)y.X + s.IconSize && y.X < (long)x.X + s.IconSize && x.Y < (long)y.Y + s.IconSize && y.Y < (long)x.Y + s.IconSize;
                    Require(!overlap, "Two icon rectangles overlap.");
                }
            }
        }
        private static DesktopSnapshot Standard() { return Fixture(0, 0, 1920, 1032, 96, 76, 88, 32, true); }
        private static DesktopSnapshot Fixture(int left, int top, int width, int height, uint dpi, int spacingX, int spacingY, int icon, bool known) {
            var primary = new DisplayInfo {
                DeviceName = "\\\\.\\DISPLAY1", DeviceId = "TEST-PRIMARY", IsPrimary = true,
                Bounds = new IntRect { Left = left, Top = top, Right = left + width, Bottom = top + height + (int)(48 * dpi / 96) },
                WorkArea = new IntRect { Left = left, Top = top, Right = left + width, Bottom = top + height }, DpiX = dpi, DpiY = dpi
            };
            var s = new DesktopSnapshot { Primary = primary, Displays = new List<DisplayInfo> { primary }, Items = new List<DesktopItem>(), ViewOrigin = new IntPoint(left, top), Spacing = new IntPoint(spacingX, spacingY), IconSize = icon };
            if (known) {
                s.Items.Add(Item("This PC", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", false));
                foreach (string name in new[] { "NetUtils", "Dev", "office", "model", "social", "tools", "media", "net" }) s.Items.Add(Item(name, name, false));
                foreach (string name in new[] { "Microsoft Edge", "ChatGPT", "FocusTimer", "Downloads", "align", "Research", "Projects", "Courses", "Music", "LabReport" }) s.Items.Add(Item(name, name + ".lnk", false));
                s.Items.Add(Item("Recycle Bin", "::{645FF040-5081-101B-9F08-00AA002F954E}", false));
                s.Items.Add(Item("Schedule.pdf", "Schedule.pdf", false));
                s.Items.Add(Item("notes.pdf", "notes.pdf", false));
            }
            return s;
        }
        private static DesktopItem Item(string name, string file, bool shared) {
            string path = file.StartsWith("::", StringComparison.Ordinal) ? file : (shared ? @"C:\Users\Public\Desktop\" : @"C:\Users\Test\Desktop\") + file;
            return new DesktopItem { Id = path, Name = name, ParsingName = path, Position = new IntPoint(17, 23), ViewPosition = new IntPoint(17, 23) };
        }
        private static DesktopItem WorkItem(string name,string file,bool shared) {
            var item=Item(name,file,shared);
            item.IsWorkShortcut=true;
            return item;
        }
        private static void AddSecondary(DesktopSnapshot s, int left, int top, int width, int height) {
            s.Displays.Add(new DisplayInfo { DeviceName = "TEST-SECONDARY-" + s.Displays.Count, DeviceId = "SECONDARY-" + s.Displays.Count, IsPrimary = false,
                Bounds = new IntRect { Left = left, Top = top, Right = left + width, Bottom = top + height },
                WorkArea = new IntRect { Left = left, Top = top, Right = left + width, Bottom = top + height }, DpiX = 96, DpiY = 96 });
        }
    }
}

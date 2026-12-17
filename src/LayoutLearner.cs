using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopAlign {
    // Learns only a rule set. It never moves desktop items or writes configuration files.
    public static class LayoutLearner {
        public static LayoutRules Learn(DesktopSnapshot snapshot,LayoutRules previous) {
            if(previous==null) throw new InvalidOperationException("缺少原有桌面规则，未保存新布局。");
            int left,top;
            var grid=LayoutPlanner.Measure(snapshot,out left,out top);
            var area=snapshot.Primary.WorkArea;
            var saved=new List<SavedSidePlacement>();
            var work=new List<DesktopItem>();
            var occupied=new HashSet<int>();
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in snapshot.Items) {
                if(!ids.Add(item.Id)) throw new InvalidOperationException("桌面项目身份重复，无法学习布局；旧规则保持不变。");
                var p=item.Position;
                if(p==null || p.X<area.Left || p.Y<area.Top || (long)p.X+snapshot.IconSize>area.Right || (long)p.Y+snapshot.IconSize>area.Bottom)
                    throw new InvalidOperationException("请先把所有桌标移到主屏内，再保存排列；旧规则保持不变。");
                int col=(int)Math.Round((p.X-(double)area.Left-left)/snapshot.Spacing.X,MidpointRounding.AwayFromZero);
                int row=(int)Math.Round((p.Y-(double)area.Top-top)/snapshot.Spacing.Y,MidpointRounding.AwayFromZero);
                if(col<0 || col>=grid.Columns || row<0 || row>=grid.Rows
                    || Math.Abs(p.X-((long)area.Left+left+(long)col*snapshot.Spacing.X))>2
                    || Math.Abs(p.Y-((long)area.Top+top+(long)row*snapshot.Spacing.Y))>2)
                    throw new InvalidOperationException("有桌标没有对齐当前桌面网格，请先对齐后保存；旧规则保持不变。");
                if(!occupied.Add(col*grid.Rows+row)) throw new InvalidOperationException("有桌标占用了同一个网格位置，请分开后保存；旧规则保持不变。");
                bool sideColumn=col<2 || col>=grid.Columns-2;
                bool explicitWork=(previous.Work??new string[0]).Any(name=>LayoutPlanner.Matches(item,name));
                bool workEntry=item.IsWorkShortcut || explicitWork;
                // A centered work row can reach the inner edge columns on a narrow screen.
                // Keep a known side entry there, but allow it to become work when moved into the middle.
                if(row==0 && col>0 && col<grid.Columns-1 && workEntry
                    && (!sideColumn || !IsPreviousSide(item,previous))) {
                    work.Add(item);
                } else if(sideColumn) {
                    bool right=col>=grid.Columns-2;
                    bool bottom=right && row>=grid.Rows/2;
                    saved.Add(new SavedSidePlacement {
                        Id=item.Id,Name=item.Name,Side=right?"right":"left",Column=right?grid.Columns-1-col:col,
                        Row=bottom?grid.Rows-1-row:row,FromBottom=bottom
                    });
                } else if(row==0) {
                    throw new InvalidOperationException("顶部中间发现非工作入口“"+item.Name+"”。请把软件或临时文件放到左右两列或中间下方后，再保存排列；旧规则保持不变。");
                }
            }
            // Validate the actual rectangles as well as the grid cells before accepting a rule set.
            LayoutPlanner.Validate(snapshot,snapshot.Items.Select(i=>new DesktopPlacement{Id=i.Id,X=i.Position.X,Y=i.Position.Y}).ToList());
            return new LayoutRules {
                Left=Copy(previous.Left),Right=Copy(previous.Right),Quick=Copy(previous.Quick),BottomRight=Copy(previous.BottomRight),
                Work=work.OrderBy(i=>i.Position.X).ThenBy(i=>i.Id,StringComparer.Ordinal).Select(i=>i.Id).ToArray(),
                SavedSides=saved.OrderBy(s=>s.Side=="left"?0:1).ThenBy(s=>s.Column)
                    .ThenBy(s=>s.FromBottom?1:0).ThenBy(s=>s.FromBottom?-s.Row:s.Row).ThenBy(s=>s.Id,StringComparer.Ordinal).ToArray()
            };
        }
        private static bool IsPreviousSide(DesktopItem item,LayoutRules previous) {
            if(previous.SavedSides!=null)
                return previous.SavedSides.Any(side=>side!=null && LayoutPlanner.Matches(item,side.Id));
            return Copy(previous.Left).Concat(Copy(previous.Right)).Concat(Copy(previous.Quick)).Concat(Copy(previous.BottomRight))
                .Any(name=>LayoutPlanner.Matches(item,name));
        }
        private static string[] Copy(string[] values) { return values==null?new string[0]:(string[])values.Clone(); }
    }
}

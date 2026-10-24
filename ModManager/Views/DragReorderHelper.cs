using System;
using System.Windows;
using System.Windows.Controls;

namespace ModManager.Views
{
    /// <summary>
    /// 列表内部拖拽排序的公共工具：数据格式常量 + 插入位置计算。
    /// 只负责"拖到哪里"，移动集合与持久化由 ViewModel 完成。
    /// </summary>
    internal static class DragReorderHelper
    {
        public const string ModFormat = "ModManager.Reorder.Mod";
        public const string CharacterFormat = "ModManager.Reorder.Character";

        /// <summary>
        /// 根据鼠标位置计算插入索引（语义：插到返回索引处，即原第 index 项之前）。
        /// 落在某个项上时按其在主轴上的前后半区决定插到该项之前/之后；
        /// 落在空白间隙时取距离最近的项做同样判断。
        /// </summary>
        /// <param name="listBox">目标列表。</param>
        /// <param name="pos">相对列表的鼠标坐标。</param>
        /// <param name="horizontalFlow">true 适用于横向 WrapPanel（按左右半区），false 适用于纵向列表（按上下半区）。</param>
        /// <returns>插入索引；无法定位时返回 -1。</returns>
        public static int GetInsertionIndex(ListBox listBox, Point pos, bool horizontalFlow)
        {
            int bestIndex = -1;
            bool bestAfter = false;
            double bestDistance = double.MaxValue;

            for (int i = 0; i < listBox.Items.Count; i++)
            {
                if (listBox.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container) continue;

                var origin = container.TransformToAncestor(listBox).Transform(new Point(0, 0));
                var bounds = new Rect(origin, new Size(container.ActualWidth, container.ActualHeight));
                var center = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                bool after = horizontalFlow ? pos.X > center.X : pos.Y > center.Y;

                if (bounds.Contains(pos))
                    return i + (after ? 1 : 0);

                double dx = Math.Max(Math.Max(bounds.Left - pos.X, pos.X - bounds.Right), 0);
                double dy = Math.Max(Math.Max(bounds.Top - pos.Y, pos.Y - bounds.Bottom), 0);
                double distance = dx * dx + dy * dy;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                    bestAfter = after;
                }
            }

            return bestIndex < 0 ? -1 : bestIndex + (bestAfter ? 1 : 0);
        }

        /// <summary>
        /// 计算插入指示线的位置矩形（列表坐标系）：
        /// 横向流（角色网格）是竖线，纵向流（Mod 列表）是横线，
        /// 落在两个项之间的间隙处；插到最前/最后时贴着端点项。
        /// </summary>
        public static bool TryGetInsertionLine(ListBox listBox, Point pos, bool horizontalFlow, out Rect lineRect)
        {
            lineRect = Rect.Empty;
            int index = GetInsertionIndex(listBox, pos, horizontalFlow);
            if (index < 0) return false;

            var before = index > 0 ? GetContainer(listBox, index - 1) : null;
            var after = index < listBox.Items.Count ? GetContainer(listBox, index) : null;
            var beforeBounds = GetVisibleBounds(listBox, before);
            var afterBounds = GetVisibleBounds(listBox, after);

            const double thickness = 2.0;
            if (horizontalFlow)
            {
                // 竖线：优先落在前后两项的间隙；跨界换行时贴在 before 右侧。
                // 长度取项高的 2/3，在所在行内垂直居中。
                if (beforeBounds != null && afterBounds != null
                    && Math.Abs(afterBounds.Value.Top - beforeBounds.Value.Top) < 1)
                {
                    double x = (beforeBounds.Value.Right + afterBounds.Value.Left) / 2;
                    double top = Math.Min(beforeBounds.Value.Top, afterBounds.Value.Top);
                    double height = Math.Max(beforeBounds.Value.Height, afterBounds.Value.Height) * 2.0 / 3.0;
                    double y = top + (Math.Max(beforeBounds.Value.Bottom, afterBounds.Value.Bottom) - top - height) / 2;
                    lineRect = new Rect(x - thickness / 2, y, thickness, height);
                }
                else if (beforeBounds != null)
                {
                    double x = beforeBounds.Value.Right - thickness / 2 + 1;
                    double y = beforeBounds.Value.Top + beforeBounds.Value.Height / 6;
                    lineRect = new Rect(x, y, thickness, beforeBounds.Value.Height * 2.0 / 3.0);
                }
                else if (afterBounds != null)
                {
                    double x = afterBounds.Value.Left - thickness / 2 - 1;
                    double y = afterBounds.Value.Top + afterBounds.Value.Height / 6;
                    lineRect = new Rect(x, y, thickness, afterBounds.Value.Height * 2.0 / 3.0);
                }
            }
            else
            {
                // 横线：落在上下两项的间隙。长度取项宽的 2/3，水平居中。
                if (beforeBounds != null && afterBounds != null)
                {
                    double y = (beforeBounds.Value.Bottom + afterBounds.Value.Top) / 2;
                    double left = Math.Min(beforeBounds.Value.Left, afterBounds.Value.Left);
                    double width = Math.Max(beforeBounds.Value.Width, afterBounds.Value.Width) * 2.0 / 3.0;
                    double x = left + (Math.Max(beforeBounds.Value.Right, afterBounds.Value.Right) - left - width) / 2;
                    lineRect = new Rect(x, y - thickness / 2, width, thickness);
                }
                else if (beforeBounds != null)
                {
                    double y = beforeBounds.Value.Bottom - thickness / 2 + 1;
                    double x = beforeBounds.Value.Left + beforeBounds.Value.Width / 6;
                    lineRect = new Rect(x, y, beforeBounds.Value.Width * 2.0 / 3.0, thickness);
                }
                else if (afterBounds != null)
                {
                    double y = afterBounds.Value.Top - thickness / 2 - 1;
                    double x = afterBounds.Value.Left + afterBounds.Value.Width / 6;
                    lineRect = new Rect(x, y, afterBounds.Value.Width * 2.0 / 3.0, thickness);
                }
            }

            return !lineRect.IsEmpty;
        }

        private static FrameworkElement? GetContainer(ListBox listBox, int index) =>
            listBox.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;

        private static Rect? GetVisibleBounds(ListBox listBox, FrameworkElement? container)
        {
            if (container == null || double.IsNaN(container.ActualWidth) || container.ActualWidth <= 0) return null;
            var origin = container.TransformToAncestor(listBox).Transform(new Point(0, 0));
            return new Rect(origin, new Size(container.ActualWidth, container.ActualHeight));
        }
    }
}

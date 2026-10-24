using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ModManager.Views
{
    /// <summary>
    /// 拖动排序时的插入位置指示线：在列表上叠加一条圆头短线，
    /// LineRect 为 Empty 时隐藏。方向由矩形的宽高决定（宽=横线，高=竖线）。
    /// </summary>
    internal sealed class DragInsertionAdorner : Adorner
    {
        private Rect _lineRect = Rect.Empty;

        public DragInsertionAdorner(UIElement adornedElement) : base(adornedElement)
        {
            IsHitTestVisible = false;
        }

        /// <summary>更新指示线位置；传 Rect.Empty 隐藏。</summary>
        public void Update(Rect lineRect)
        {
            if (_lineRect == lineRect) return;
            _lineRect = lineRect;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (_lineRect.IsEmpty) return;

            var brush = Application.Current.TryFindResource("ThemeAccentBrush") as Brush ?? Brushes.DodgerBlue;
            var pen = new Pen(brush, 2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };

            // 矩形描述的是线的包围盒：窄高为竖线、宽矮为横线，沿中轴画（不能按对角线连）
            Point start, end;
            if (_lineRect.Width <= _lineRect.Height)
            {
                double x = _lineRect.X + _lineRect.Width / 2;
                start = new Point(x, _lineRect.Y);
                end = new Point(x, _lineRect.Bottom);
            }
            else
            {
                double y = _lineRect.Y + _lineRect.Height / 2;
                start = new Point(_lineRect.X, y);
                end = new Point(_lineRect.Right, y);
            }

            drawingContext.DrawLine(pen, start, end);
        }
    }
}

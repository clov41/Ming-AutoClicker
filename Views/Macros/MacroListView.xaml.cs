using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Ming_AutoClicker.Models;
using Ming_AutoClicker.ViewModels;

namespace Ming_AutoClicker.Views.Macros
{
    public partial class MacroListView : UserControl
    {
        /// <summary>
        /// 请求编辑宏事件
        /// </summary>
        public event EventHandler<MacroProfile>? RequestEdit;
        public event EventHandler<MacroProfile>? RequestHotkey;

        private const string MacroDragFormat = "MingAutoClicker.MacroProfile";
        private Point _dragStart;
        private MacroProfile? _dragMacro;
        private int _dropIndex;
        private InsertionAdorner? _dropAdorner;

        public MacroListView()
        {
            InitializeComponent();
        }
        private void OnHotkeyClick(object sender, RoutedEventArgs e) { if (sender is FrameworkElement f && f.DataContext is MacroProfile m) RequestHotkey?.Invoke(this,m); }

        private void OnMacroDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsEnabled) return;
            for (var node = e.OriginalSource as DependencyObject; node != null; node = ParentOf(node))
            {
                if (node is Button) return;
            }
            if (sender is ListBox list && list.SelectedItem is MacroProfile macro)
            {
                RequestEdit?.Invoke(this, macro);
                e.Handled = true;
            }
        }

        private void OnEditClick(object sender, RoutedEventArgs e)
        {
            // 获取按钮所在的数据上下文（即 MacroProfile）
            if (sender is FrameworkElement element && element.DataContext is MacroProfile macro)
            {
                RequestEdit?.Invoke(this, macro);
            }
        }

        private void OnMacroListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragMacro = null;
            if (!IsEnabled || e.LeftButton != MouseButtonState.Pressed) return;
            for (var node = e.OriginalSource as DependencyObject; node != null; node = ParentOf(node))
            {
                if (node is Button) return;
            }
            if (FindContainer(e.OriginalSource as DependencyObject) is { DataContext: MacroProfile macro })
            {
                _dragMacro = macro;
                _dragStart = e.GetPosition(MacroListBox);
            }
        }

        private void OnMacroListPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragMacro == null) return;
            var position = e.GetPosition(MacroListBox);
            if (Math.Abs(position.X - _dragStart.X) < 6 && Math.Abs(position.Y - _dragStart.Y) < 6) return;
            var macro = _dragMacro;
            _dragMacro = null;
            MacroListBox.Focus();
            DragDrop.DoDragDrop(MacroListBox, new DataObject(MacroDragFormat, macro), DragDropEffects.Move);
            RemoveDropAdorner();
        }

        private void OnMacroListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragMacro = null;
            RemoveDropAdorner();
        }

        private void OnMacroListDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(MacroDragFormat))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            var position = e.GetPosition(MacroListBox);
            var container = FindContainer(e.OriginalSource as DependencyObject)
                ?? FindContainer(MacroListBox.InputHitTest(position) as DependencyObject);
            if (container?.DataContext is not MacroProfile)
            {
                _dropIndex = MacroListBox.Items.Count;
                var bottom = MacroListBox.ActualHeight - 4;
                if (MacroListBox.Items.Count > 0 &&
                    MacroListBox.ItemContainerGenerator.ContainerFromIndex(MacroListBox.Items.Count - 1) is ListBoxItem last)
                {
                    var lastBounds = last.TransformToAncestor(MacroListBox).TransformBounds(new Rect(last.RenderSize));
                    bottom = Math.Max(bottom, lastBounds.Bottom + 2);
                }
                ShowDropAdorner(Math.Max(2, bottom));
                return;
            }

            var bounds = container.TransformToAncestor(MacroListBox).TransformBounds(new Rect(container.RenderSize));
            var after = position.Y > bounds.Top + bounds.Height / 2;
            var index = MacroListBox.ItemContainerGenerator.IndexFromContainer(container);
            _dropIndex = after ? index + 1 : index;
            ShowDropAdorner(after ? bounds.Bottom : bounds.Top);
        }

        private void OnMacroListDragLeave(object sender, DragEventArgs e) => RemoveDropAdorner();

        private void OnMacroListDrop(object sender, DragEventArgs e)
        {
            RemoveDropAdorner();
            if (!e.Data.GetDataPresent(MacroDragFormat) ||
                e.Data.GetData(MacroDragFormat) is not MacroProfile macro ||
                DataContext is not MainViewModel viewModel)
            {
                return;
            }

            e.Handled = true;
            var oldIndex = viewModel.Macros.IndexOf(macro);
            if (oldIndex < 0) return;
            var target = Math.Clamp(_dropIndex, 0, viewModel.Macros.Count);
            if (target > oldIndex) target--;
            target = Math.Clamp(target, 0, viewModel.Macros.Count - 1);
            if (target != oldIndex)
                viewModel.MoveMacro(oldIndex, target);
        }

        private ListBoxItem? FindContainer(DependencyObject? source)
        {
            while (source != null && source is not ListBoxItem)
                source = ParentOf(source);
            return source as ListBoxItem;
        }

        private static DependencyObject? ParentOf(DependencyObject node) =>
            node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);

        private void ShowDropAdorner(double y)
        {
            if (_dropAdorner == null)
            {
                var layer = AdornerLayer.GetAdornerLayer(MacroListBox);
                if (layer == null) return;
                _dropAdorner = new InsertionAdorner(MacroListBox);
                layer.Add(_dropAdorner);
            }
            _dropAdorner.Y = y;
        }

        private void RemoveDropAdorner()
        {
            if (_dropAdorner == null) return;
            AdornerLayer.GetAdornerLayer(MacroListBox)?.Remove(_dropAdorner);
            _dropAdorner = null;
        }

        /// <summary>Draws a blue insertion line while a macro card is dragged over the list.</summary>
        private sealed class InsertionAdorner : Adorner
        {
            private static readonly Pen LinePen;
            private static readonly Brush DotBrush;
            private double _y;

            static InsertionAdorner()
            {
                var accent = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(0, 113, 227), 0),
                        new GradientStop(Color.FromRgb(88, 86, 214), 1)
                    }, new Point(0, 0.5), new Point(1, 0.5));
                accent.Freeze();
                LinePen = new Pen(accent, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                LinePen.Freeze();
                DotBrush = accent;
            }

            public InsertionAdorner(UIElement adornedElement) : base(adornedElement)
            {
                IsHitTestVisible = false;
            }

            public double Y
            {
                get => _y;
                set
                {
                    _y = value;
                    InvalidateVisual();
                }
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                var width = AdornedElement.RenderSize.Width;
                if (width <= 16) return;
                var y = Math.Clamp(_y, 1, Math.Max(1, AdornedElement.RenderSize.Height - 1));
                drawingContext.DrawLine(LinePen, new Point(12, y), new Point(width - 8, y));
                drawingContext.DrawEllipse(DotBrush, null, new Point(12, y), 3.5, 3.5);
                drawingContext.DrawEllipse(DotBrush, null, new Point(width - 8, y), 3.5, 3.5);
            }
        }
    }
}

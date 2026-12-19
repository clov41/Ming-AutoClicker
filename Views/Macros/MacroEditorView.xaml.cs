using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Ming_AutoClicker.Models;
using Ming_AutoClicker.ViewModels;
using Ming_AutoClicker.Views.ImageMatching;

namespace Ming_AutoClicker.Views.Macros
{
    public partial class MacroEditorView : UserControl
    {
        /// <summary>
        /// 请求关闭编辑器事件（返回列表视图）
        /// </summary>
        public event EventHandler? RequestClose;

        /// <summary>
        /// 请求保存编辑结果事件（将编辑数据写回原始宏）
        /// </summary>
        public event EventHandler<MacroProfile>? RequestSave;

        private const string ActionDragFormat = "MingAutoClicker.MacroAction";
        private MacroEditorViewModel? _viewModel;
        private Point _dragStart;
        private MacroAction? _dragAction;
        private int _dropIndex;
        private InsertionAdorner? _dropAdorner;

        public MacroEditorView()
        {
            InitializeComponent();

            DataContextChanged += OnDataContextChanged;
        }

        private void OnAddActionClick(object sender, RoutedEventArgs e) => OpenAddActionMenu();

        private void OnActionSelectionChanged(object sender, SelectionChangedEventArgs e) =>
            _viewModel?.SetSelectedActions(ActionListBox.SelectedItems.OfType<MacroAction>().ToList());

        private void OnImagePointSelected(object sender, ImagePointSelectedEventArgs e) =>
            _viewModel?.SetImageClickPoint(e.Point);

        private void OnAddActionPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Down) return;
            e.Handled = true;
            OpenAddActionMenu();
        }

        private void OpenAddActionMenu()
        {
            var menu = AddActionButton.ContextMenu;
            menu.PlacementTarget = AddActionButton;
            menu.IsOpen = true;
            menu.Focus();
        }

        private void OnActionListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _dragAction = null;
            if (FindContainer(e.OriginalSource as DependencyObject) is { DataContext: MacroAction action })
            {
                _dragAction = action;
                _dragStart = e.GetPosition(ActionListBox);
            }
        }

        private void OnActionListPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragAction == null) return;
            var position = e.GetPosition(ActionListBox);
            if (Math.Abs(position.X - _dragStart.X) < 6 && Math.Abs(position.Y - _dragStart.Y) < 6) return;
            var action = _dragAction;
            _dragAction = null;
            ActionListBox.Focus();
            DragDrop.DoDragDrop(ActionListBox, new DataObject(ActionDragFormat, action), DragDropEffects.Move);
            RemoveDropAdorner();
        }

        private void OnActionListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragAction = null;
            RemoveDropAdorner();
        }

        private void OnActionListDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(ActionDragFormat))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            var position = e.GetPosition(ActionListBox);
            var item = FindContainer(e.OriginalSource as DependencyObject);
            if (item?.DataContext is not MacroAction)
            {
                _dropIndex = _viewModel?.Actions.Count ?? 0;
                ShowDropAdorner(Math.Max(2, ActionListBox.ActualHeight - 2));
                return;
            }
            var bounds = item.TransformToAncestor(ActionListBox)
                .TransformBounds(new Rect(item.RenderSize));
            var after = position.Y > bounds.Top + bounds.Height / 2;
            var index = ActionListBox.ItemContainerGenerator.IndexFromContainer(item);
            _dropIndex = after ? index + 1 : index;
            ShowDropAdorner(after ? bounds.Bottom : bounds.Top);
        }

        private void OnActionListDragLeave(object sender, DragEventArgs e) => RemoveDropAdorner();

        private void OnActionListDrop(object sender, DragEventArgs e)
        {
            RemoveDropAdorner();
            if (!e.Data.GetDataPresent(ActionDragFormat) ||
                e.Data.GetData(ActionDragFormat) is not MacroAction action ||
                _viewModel == null)
            {
                return;
            }
            var actions = _viewModel.Actions;
            var oldIndex = actions.IndexOf(action);
            if (oldIndex < 0) return;
            var target = Math.Clamp(_dropIndex, 0, actions.Count);
            if (target > oldIndex) target--;
            target = Math.Clamp(target, 0, actions.Count - 1);
            e.Handled = true;
            if (target == oldIndex) return;
            actions.Move(oldIndex, target);
            // Refresh selection-dependent commands and inspector bindings after a drag reorder.
            _viewModel.SelectedAction = null;
            _viewModel.SelectedAction = action;
            ActionListBox.SelectedItem = action;
        }

        private ListBoxItem? FindContainer(DependencyObject? source)
        {
            while (source != null && source is not ListBoxItem)
            {
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return source as ListBoxItem;
        }

        private void ShowDropAdorner(double y)
        {
            if (_dropAdorner == null)
            {
                var layer = AdornerLayer.GetAdornerLayer(ActionListBox);
                if (layer == null) return;
                _dropAdorner = new InsertionAdorner(ActionListBox);
                layer.Add(_dropAdorner);
            }
            _dropAdorner.Y = y;
        }

        private void RemoveDropAdorner()
        {
            if (_dropAdorner == null) return;
            AdornerLayer.GetAdornerLayer(ActionListBox)?.Remove(_dropAdorner);
            _dropAdorner = null;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // 取消旧订阅
            if (_viewModel != null)
            {
                _viewModel.SaveCompleted -= OnSaveCompleted;
                _viewModel.CancelCompleted -= OnCancelCompleted;
            }

            _viewModel = e.NewValue as MacroEditorViewModel;

            // 订阅新 ViewModel 的专用事件
            if (_viewModel != null)
            {
                _viewModel.SaveCompleted += OnSaveCompleted;
                _viewModel.CancelCompleted += OnCancelCompleted;
            }
        }

        private void OnSaveCompleted(object? sender, EventArgs e)
        {
            if (_viewModel == null) return;

            // 先触发保存事件，将编辑数据写回原始宏
            RequestSave?.Invoke(this, _viewModel.Macro);

            // 延迟关闭，让用户看到状态消息
            Dispatcher.BeginInvoke(() =>
            {
                RequestClose?.Invoke(this, EventArgs.Empty);
            }, System.Windows.Threading.DispatcherPriority.Background);
        }

        private void OnCancelCompleted(object? sender, EventArgs e)
        {
            // 取消时直接关闭，不写回
            Dispatcher.BeginInvoke(() =>
            {
                RequestClose?.Invoke(this, EventArgs.Empty);
            }, System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>Draws a glowing insertion line while a step card is dragged over the flow board.</summary>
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
                drawingContext.DrawLine(LinePen, new Point(10, y), new Point(width - 10, y));
                drawingContext.DrawEllipse(DotBrush, null, new Point(10, y), 3.5, 3.5);
                drawingContext.DrawEllipse(DotBrush, null, new Point(width - 10, y), 3.5, 3.5);
            }
        }
    }
}
using System.Windows;
using System.Windows.Controls;
using Ming_AutoClicker.ViewModels;

namespace Ming_AutoClicker.Views.AutoClick
{
    public partial class AutoClickView : UserControl
    {
        public AutoClickView()
        {
            InitializeComponent();
        }

        private void OnIntervalPresetClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string value } && DataContext is AutoClickViewModel viewModel)
                viewModel.IntervalText = value;
        }
    }
}
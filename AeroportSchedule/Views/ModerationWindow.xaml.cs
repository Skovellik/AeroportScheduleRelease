using System.Windows;
using AeroportSchedule.ViewModels;

namespace AeroportSchedule.Views
{
    public partial class ModerationWindow : Window
    {
        private readonly ModerationViewModel _vm;

        public ModerationWindow()
        {
            InitializeComponent();
            _vm = new ModerationViewModel();
            DataContext = _vm;
            Loaded += (s, e) => _vm.Reload();
        }
    }
}

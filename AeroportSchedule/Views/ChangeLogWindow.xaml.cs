using System.Windows;
using AeroportSchedule.ViewModels;

namespace AeroportSchedule.Views
{
    public partial class ChangeLogWindow : Window
    {
        private readonly ChangeLogViewModel _vm;

        public ChangeLogWindow()
        {
            InitializeComponent();
            _vm = new ChangeLogViewModel();
            DataContext = _vm;
            Loaded += (s, e) => _vm.Load();
        }
    }
}

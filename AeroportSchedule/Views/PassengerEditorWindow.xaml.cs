using System.Windows;
using AeroportSchedule.ViewModels;

namespace AeroportSchedule.Views
{
    public partial class PassengerEditorWindow : Window
    {
        private readonly PassengerEditorViewModel _vm;

        public PassengerEditorWindow(int? passengerId = null)
        {
            InitializeComponent();
            _vm = new PassengerEditorViewModel(passengerId);
            _vm.RequestClose += ok =>
            {
                DialogResult = ok;
                Close();
            };
            DataContext = _vm;
        }
    }
}

using System.Collections.ObjectModel;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Windows.Input;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    /// <summary>
    /// Список пассажиров с регистрацией новых и редактированием.
    /// Регистрация пассажиров — обязанность работника кассы.
    /// </summary>
    public class PassengerListViewModel : ViewModelBase
    {
        private ObservableCollection<Passenger> _passengers;
        private Passenger _selected;
        private readonly IDialogService _dialogs;

        public PassengerListViewModel(IDialogService dialogs = null)
        {
            _dialogs = dialogs ?? new DialogService();

            AddCommand = new RelayCommand(Add);
            EditCommand = new RelayCommand(Edit, () => Selected != null);
            DeleteCommand = new RelayCommand(Delete, () => Selected != null);
        }

        /// <summary>Регистрация и правка пассажиров — работа кассы и администратора.</summary>
        public bool IsWorkerOrAdmin => Session.CanEdit;

        public ObservableCollection<Passenger> Passengers
        {
            get => _passengers;
            set => SetProperty(ref _passengers, value);
        }

        public Passenger Selected
        {
            get => _selected;
            set => SetProperty(ref _selected, value);
        }

        public ICommand AddCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand DeleteCommand { get; }

        public void Load()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                Passengers = new ObservableCollection<Passenger>(
                    ctx.Passenger.OrderBy(p => p.LastName).ToList());
            }
        }

        private void Add()
        {
            if (_dialogs.ShowPassengerEditor() == true)
                Load();
        }

        private void Edit()
        {
            if (Selected == null) return;
            if (_dialogs.ShowPassengerEditor(Selected.PassengerID) == true)
                Load();
        }

        private void Delete()
        {
            if (Selected == null) return;

            if (!_dialogs.Confirm($"Удалить пассажира {Selected.LastName} {Selected.FirstName}?"))
                return;

            using (var ctx = new AirportScheduleDBEntities())
            {
                var p = ctx.Passenger.Find(Selected.PassengerID);
                if (p == null)
                {
                    Load();
                    return;
                }

                // По пассажиру могут существовать билеты — внешнему ключу не должно ничего мешать.
                if (ctx.Ticket.Any(t => t.PassengerID == p.PassengerID))
                {
                    _dialogs.ShowMessage("У пассажира есть оформленные билеты — удалить запись нельзя.");
                    return;
                }

                try
                {
                    ctx.Passenger.Remove(p);
                    ctx.SaveChanges();
                }
                catch (DbUpdateException ex)
                {
                    _dialogs.ShowMessage("Не удалось удалить пассажира: " + ex.GetBaseException().Message);
                    return;
                }
            }

            Selected = null;
            Load();
        }
    }
}

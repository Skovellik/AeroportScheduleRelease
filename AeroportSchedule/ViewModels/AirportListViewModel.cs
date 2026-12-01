using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    public class AirportListViewModel : ViewModelBase
    {
        private readonly IDialogService _dialogs;
        private ObservableCollection<Airport> _airports;
        private Airport _selected;

        public AirportListViewModel(IDialogService dialogs)
        {
            _dialogs = dialogs;
            RefreshCommand = new RelayCommand(Load);
            AddCommand = new RelayCommand(Add);
            EditCommand = new RelayCommand(Edit, () => Selected != null);
            DeleteCommand = new RelayCommand(Delete, () => Selected != null);
        }

        public ObservableCollection<Airport> Airports
        {
            get => _airports;
            set => SetProperty(ref _airports, value);
        }

        public Airport Selected
        {
            get => _selected;
            set => SetProperty(ref _selected, value);
        }

        public ICommand RefreshCommand { get; }
        public ICommand AddCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand DeleteCommand { get; }

        public void Load()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                Airports = new ObservableCollection<Airport>(
                    ctx.Airport.OrderBy(a => a.IATACode).ToList());
            }
        }

        private void Add()
        {
            // Окно создаётся через IDialogService, а не напрямую из ViewModel.
            if (_dialogs.ShowAirportEditor() == true) Load();
        }

        private void Edit()
        {
            if (Selected == null) return;
            if (_dialogs.ShowAirportEditor(Selected.AirportID) == true) Load();
        }

        private void Delete()
        {
            if (Selected == null) return;
            if (!_dialogs.Confirm($"Удалить аэропорт {Selected.IATACode}?")) return;

            using (var ctx = new AirportScheduleDBEntities())
            {
                // Проверка на использование в рейсах
                bool used = ctx.Flight.Any(f => f.DepartureAirportID == Selected.AirportID
                                             || f.ArrivalAirportID == Selected.AirportID);
                if (used)
                {
                    _dialogs.ShowMessage("Аэропорт используется в рейсах. Удаление невозможно.");
                    return;
                }

                var a = ctx.Airport.Find(Selected.AirportID);
                if (a != null)
                {
                    try
                    {
                        ctx.Airport.Remove(a);
                        ctx.SaveChanges();
                    }
                    catch (System.Data.Entity.Infrastructure.DbUpdateException ex)
                    {
                        _dialogs.ShowMessage("Не удалось удалить аэропорт: " + ex.GetBaseException().Message);
                        return;
                    }
                }
            }

            Selected = null;
            Load();
        }
    }
}

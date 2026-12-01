using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.Validation;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace AeroportSchedule.ViewModels
{
    public class PassengerEditorViewModel : ViewModelBase
    {
        private readonly int? _passengerId;
        private Passenger _passenger;

        public PassengerEditorViewModel(int? passengerId)
        {
            _passengerId = passengerId;
            SaveCommand = new RelayCommand(Save, CanSave);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(false));
            Load();
        }

        public event Action<bool> RequestClose;

        public Passenger Passenger
        {
            get => _passenger;
            set => SetProperty(ref _passenger, value);
        }

        public string Title => _passengerId.HasValue ? "Редактирование пассажира" : "Новый пассажир";

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        private void Load()
        {
            if (_passengerId.HasValue)
            {
                using (var ctx = new AirportScheduleDBEntities())
                {
                    var p = ctx.Passenger.AsNoTracking().FirstOrDefault(x => x.PassengerID == _passengerId.Value);
                    Passenger = p ?? new Passenger();
                }
            }
            else
            {
                Passenger = new Passenger();
            }
        }

        private bool CanSave()
        {
            return Passenger != null
                && !string.IsNullOrWhiteSpace(Passenger.LastName)
                && !string.IsNullOrWhiteSpace(Passenger.FirstName)
                && !string.IsNullOrWhiteSpace(Passenger.PassportNumber);
        }

        private void Save()
        {
            if (!CanSave()) return;

            Passenger.LastName = Passenger.LastName.Trim();
            Passenger.FirstName = Passenger.FirstName.Trim();
            if (Passenger.MiddleName != null) Passenger.MiddleName = Passenger.MiddleName.Trim();
            if (Passenger.PassportSeries != null) Passenger.PassportSeries = Passenger.PassportSeries.Trim();
            Passenger.PassportNumber = Passenger.PassportNumber.Trim();

            using (var ctx = new AirportScheduleDBEntities())
            {
                // Один и тот же паспорт не должен принадлежать двум пассажирам.
                bool duplicate = ctx.Passenger.Any(p =>
                    p.PassportSeries == Passenger.PassportSeries &&
                    p.PassportNumber == Passenger.PassportNumber &&
                    (!_passengerId.HasValue || p.PassengerID != _passengerId.Value));

                if (duplicate)
                {
                    MessageBox.Show("Пассажир с таким номером паспорта уже зарегистрирован.",
                                    "Проверка данных", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (_passengerId.HasValue)
                {
                    ctx.Passenger.Attach(Passenger);
                    ctx.Entry(Passenger).State = EntityState.Modified;
                }
                else
                {
                    ctx.Passenger.Add(Passenger);
                }

                try
                {
                    ctx.SaveChanges();
                }
                catch (DbEntityValidationException ex)
                {
                    MessageBox.Show("Ошибка валидации:\n" + ex.GetBaseException().Message,
                                    "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                catch (DbUpdateException ex)
                {
                    MessageBox.Show("Не удалось сохранить пассажира:\n" + ex.GetBaseException().Message,
                                    "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            RequestClose?.Invoke(true);
        }
    }
}

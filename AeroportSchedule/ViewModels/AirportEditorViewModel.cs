using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace AeroportSchedule.ViewModels
{
    public class AirportEditorViewModel : ViewModelBase
    {
        private readonly int? _airportId;
        private Airport _airport;

        public AirportEditorViewModel(int? airportId = null)
        {
            _airportId = airportId;

            SaveCommand = new RelayCommand(Save, CanSave);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(false));

            LoadAirport();
        }

        public event Action<bool> RequestClose;

        public Airport Airport
        {
            get => _airport;
            set => SetProperty(ref _airport, value);
        }

        public string Title => _airportId.HasValue
            ? "Редактирование аэропорта"
            : "Новый аэропорт";

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        private void LoadAirport()
        {
            if (_airportId.HasValue)
            {
                using (var ctx = new AirportScheduleDBEntities())
                {
                    var a = ctx.Airport
                        .AsNoTracking()
                        .FirstOrDefault(x => x.AirportID == _airportId.Value);

                    Airport = a ?? new Airport();
                }
            }
            else
            {
                Airport = new Airport();
            }
        }

        private bool CanSave()
        {
            return Airport != null
                && Airport.IATACode != null
                && Airport.IATACode.Trim().Length == 3
                && (string.IsNullOrWhiteSpace(Airport.ICAOCode) || Airport.ICAOCode.Trim().Length == 4)
                && !string.IsNullOrWhiteSpace(Airport.Name)
                && !string.IsNullOrWhiteSpace(Airport.City)
                && !string.IsNullOrWhiteSpace(Airport.Country);
        }

        private void Save()
        {
            if (!CanSave()) return;

            // Коды приводим к каноническому виду, иначе в базе появляются "svo" и "SVO"
            Airport.IATACode = Airport.IATACode.Trim().ToUpperInvariant();
            Airport.ICAOCode = string.IsNullOrWhiteSpace(Airport.ICAOCode)
                ? null
                : Airport.ICAOCode.Trim().ToUpperInvariant();

            using (var ctx = new AirportScheduleDBEntities())
            {
                // Проверка уникальности IATA-кода
                bool codeExists = ctx.Airport.Any(a =>
                    a.IATACode == Airport.IATACode &&
                    (!_airportId.HasValue || a.AirportID != _airportId.Value));

                if (codeExists)
                {
                    MessageBox.Show(
                        $"Аэропорт с кодом IATA {Airport.IATACode} уже существует.",
                        "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (_airportId.HasValue)
                {
                    ctx.Airport.Attach(Airport);
                    ctx.Entry(Airport).State = EntityState.Modified;
                }
                else
                {
                    ctx.Airport.Add(Airport);
                }

                try
                {
                    ctx.SaveChanges();
                }
                catch (DbUpdateException ex)
                {
                    MessageBox.Show("Не удалось сохранить аэропорт:\n" + ex.GetBaseException().Message,
                                    "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            RequestClose?.Invoke(true);
        }
    }
}

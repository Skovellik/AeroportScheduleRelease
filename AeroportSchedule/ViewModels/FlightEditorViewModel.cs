using System;
using System.Collections.ObjectModel;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.Validation;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    public class FlightEditorViewModel : ViewModelBase
    {
        private const string StatusCancelled = "Отменён";

        private readonly int? _flightId;
        private Flight _flight;
        private ObservableCollection<Airline> _airlines;
        private ObservableCollection<Airport> _airports;
        private ObservableCollection<Aircraft> _aircrafts;

        public FlightEditorViewModel(int? flightId)
        {
            _flightId = flightId;
            SaveCommand = new RelayCommand(Save, CanSave);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(false));

            LoadDictionaries();
            LoadFlight();
        }

        public event Action<bool> RequestClose;

        public Flight Flight
        {
            get => _flight;
            set
            {
                if (SetProperty(ref _flight, value))
                {
                    OnPropertyChanged(nameof(DepartureDate));
                    OnPropertyChanged(nameof(DepartureTimeText));
                    OnPropertyChanged(nameof(ArrivalDate));
                    OnPropertyChanged(nameof(ArrivalTimeText));
                }
            }
        }

        public ObservableCollection<Airline> Airlines
        {
            get => _airlines;
            set => SetProperty(ref _airlines, value);
        }

        public ObservableCollection<Airport> Airports
        {
            get => _airports;
            set => SetProperty(ref _airports, value);
        }

        public ObservableCollection<Aircraft> Aircrafts
        {
            get => _aircrafts;
            set => SetProperty(ref _aircrafts, value);
        }

        // DatePicker хранит только дату, поэтому дата и время вводятся отдельно,
        // иначе любое редактирование обнуляло время рейса.
        public DateTime? DepartureDate
        {
            get => _flight == null ? (DateTime?)null : _flight.DepartureTime.Date;
            set
            {
                if (_flight == null || value == null) return;
                _flight.DepartureTime = value.Value.Date + _flight.DepartureTime.TimeOfDay;
                OnPropertyChanged(nameof(DepartureDate));
                OnPropertyChanged(nameof(DepartureTimeText));
            }
        }

        public string DepartureTimeText
        {
            get => _flight == null ? string.Empty : _flight.DepartureTime.ToString("HH:mm");
            set
            {
                if (_flight == null) return;
                TimeSpan time;
                if (!TryParseTime(value, out time)) return;
                _flight.DepartureTime = _flight.DepartureTime.Date + time;
                OnPropertyChanged(nameof(DepartureTimeText));
                OnPropertyChanged(nameof(DepartureDate));
            }
        }

        public DateTime? ArrivalDate
        {
            get => _flight == null ? (DateTime?)null : _flight.ArrivalTime.Date;
            set
            {
                if (_flight == null || value == null) return;
                _flight.ArrivalTime = value.Value.Date + _flight.ArrivalTime.TimeOfDay;
                OnPropertyChanged(nameof(ArrivalDate));
                OnPropertyChanged(nameof(ArrivalTimeText));
            }
        }

        public string ArrivalTimeText
        {
            get => _flight == null ? string.Empty : _flight.ArrivalTime.ToString("HH:mm");
            set
            {
                if (_flight == null) return;
                TimeSpan time;
                if (!TryParseTime(value, out time)) return;
                _flight.ArrivalTime = _flight.ArrivalTime.Date + time;
                OnPropertyChanged(nameof(ArrivalTimeText));
                OnPropertyChanged(nameof(ArrivalDate));
            }
        }

        public string Title => _flightId.HasValue ? "Редактирование рейса" : "Новый рейс";

        /// <summary>У работника кнопка сохранения меняется на «Отправить на рассмотрение».</summary>
        public string SaveButtonText => Session.IsWorker ? "Отправить на рассмотрение" : "Сохранить";

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        private static bool TryParseTime(string text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(text)) return false;

            DateTime parsed;
            var trimmed = text.Trim();
            if (DateTime.TryParse(trimmed, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out parsed)
                || DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out parsed))
            {
                time = parsed.TimeOfDay;
                return true;
            }
            return false;
        }

        private void LoadDictionaries()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                Airlines = new ObservableCollection<Airline>(ctx.Airline.OrderBy(a => a.Name).ToList());
                Airports = new ObservableCollection<Airport>(ctx.Airport.OrderBy(a => a.IATACode).ToList());
                Aircrafts = new ObservableCollection<Aircraft>(ctx.Aircraft.OrderBy(a => a.RegistrationNo).ToList());
            }
        }

        private void LoadFlight()
        {
            if (_flightId.HasValue)
            {
                using (var ctx = new AirportScheduleDBEntities())
                {
                    var f = ctx.Flight.AsNoTracking().FirstOrDefault(x => x.FlightID == _flightId.Value);
                    Flight = f ?? new Flight { DepartureTime = DateTime.Now, ArrivalTime = DateTime.Now.AddHours(2) };
                }
            }
            else
            {
                Flight = new Flight
                {
                    DepartureTime = DateTime.Now,
                    ArrivalTime = DateTime.Now.AddHours(2),
                    Status = "По расписанию"
                };
            }
        }

        private bool CanSave()
        {
            return Flight != null
                && !string.IsNullOrWhiteSpace(Flight.FlightNumber)
                && Flight.FlightNumber.Trim().Length <= 10
                && Flight.AirlineID > 0
                && Flight.DepartureAirportID > 0
                && Flight.ArrivalAirportID > 0
                && Flight.DepartureAirportID != Flight.ArrivalAirportID
                && Flight.ArrivalTime > Flight.DepartureTime
                && !string.IsNullOrWhiteSpace(Flight.Status);
        }

        private void Save()
        {
            if (!CanSave()) return;

            using (var ctx = new AirportScheduleDBEntities())
            {
                var error = ValidateAgainstDatabase(ctx);
                if (error != null)
                {
                    MessageBox.Show(error, "Проверка данных", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Работник не меняет расписание напрямую: изменения уходят
                // администратору на модерацию и применяются только после одобрения.
                if (Session.IsWorker)
                {
                    ChangeService.SubmitFlightChange(Flight, _flightId);
                    MessageBox.Show(
                        _flightId.HasValue
                            ? "Изменения отправлены на модерацию: они появятся в расписании после одобрения администратором."
                            : "Новый рейс отправлен на модерацию: он появится в расписании после одобрения администратором.",
                        "Отправлено на модерацию", MessageBoxButton.OK, MessageBoxImage.Information);
                    RequestClose?.Invoke(true);
                    return;
                }

                // Администратор применяет изменения сразу и фиксирует их в журнале.
                string action;

                if (_flightId.HasValue)
                {
                    ctx.Flight.Attach(Flight);
                    ctx.Entry(Flight).State = EntityState.Modified;
                    action = "Изменение рейса";
                }
                else
                {
                    ctx.Flight.Add(Flight);
                    action = "Создание рейса";
                }

                try
                {
                    ctx.SaveChanges();
                }
                catch (DbEntityValidationException ex)
                {
                    MessageBox.Show(DescribeValidationErrors(ex), "Ошибка валидации",
                                    MessageBoxButton.OK, MessageBoxImage.Error);
                    return;   // окно оставляем открытым, чтобы можно было исправить данные
                }
                catch (DbUpdateException ex)
                {
                    MessageBox.Show("Не удалось сохранить рейс:\n" + ex.GetBaseException().Message,
                                    "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // После SaveChanges EF проставляет реальный FlightID у нового рейса.
                ChangeService.Log(action, "Flight", Flight.FlightID,
                    $"Рейс {Flight.FlightNumber}: вылет {Flight.DepartureTime:dd.MM.yyyy HH:mm}, " +
                    $"прилёт {Flight.ArrivalTime:dd.MM.yyyy HH:mm}, статус «{Flight.Status}»" +
                    (string.IsNullOrWhiteSpace(Flight.GateNumber) ? "" : $", гейт {Flight.GateNumber}"));
            }

            RequestClose?.Invoke(true);
        }

        /// <summary>
        /// Проверки, которые нельзя сделать в CanSave, потому что они требуют запроса к БД.
        /// </summary>
        private string ValidateAgainstDatabase(AirportScheduleDBEntities ctx)
        {
            Flight.FlightNumber = Flight.FlightNumber.Trim().ToUpperInvariant();

            // 1. Дубликат номера рейса у той же авиакомпании в тот же день.
            bool duplicate = ctx.Flight.Any(f =>
                f.FlightNumber == Flight.FlightNumber &&
                f.AirlineID == Flight.AirlineID &&
                f.DepartureTime.Year == Flight.DepartureTime.Year &&
                f.DepartureTime.Month == Flight.DepartureTime.Month &&
                f.DepartureTime.Day == Flight.DepartureTime.Day &&
                (!_flightId.HasValue || f.FlightID != _flightId.Value));

            if (duplicate)
                return $"Рейс {Flight.FlightNumber} этой авиакомпании уже есть в расписании на " +
                       $"{Flight.DepartureTime:dd.MM.yyyy}.";

            // 2. Одно воздушное судно не может выполнять два рейса одновременно.
            if (Flight.AircraftID.HasValue)
            {
                var busyAircraft = ctx.Flight.FirstOrDefault(f =>
                    f.AircraftID == Flight.AircraftID &&
                    f.Status != StatusCancelled &&
                    (!_flightId.HasValue || f.FlightID != _flightId.Value) &&
                    f.DepartureTime < Flight.ArrivalTime &&
                    Flight.DepartureTime < f.ArrivalTime);

                if (busyAircraft != null)
                    return $"Воздушное судно уже занято рейсом {busyAircraft.FlightNumber} " +
                           $"({busyAircraft.DepartureTime:dd.MM HH:mm} — {busyAircraft.ArrivalTime:dd.MM HH:mm}).";

                // 3. ВС должно принадлежать той же авиакомпании, что и рейс.
                var aircraft = ctx.Aircraft.FirstOrDefault(a => a.AircraftID == Flight.AircraftID.Value);
                if (aircraft != null && aircraft.AirlineID != Flight.AirlineID)
                    return $"Воздушное судно {aircraft.RegistrationNo} принадлежит другой авиакомпании.";
            }

            // 4. Один гейт не может принимать два рейса одновременно.
            if (!string.IsNullOrWhiteSpace(Flight.GateNumber))
            {
                Flight.GateNumber = Flight.GateNumber.Trim().ToUpperInvariant();

                var busyGate = ctx.Flight.FirstOrDefault(f =>
                    f.GateNumber == Flight.GateNumber &&
                    f.Status != StatusCancelled &&
                    (!_flightId.HasValue || f.FlightID != _flightId.Value) &&
                    f.DepartureTime < Flight.ArrivalTime &&
                    Flight.DepartureTime < f.ArrivalTime);

                if (busyGate != null)
                    return $"Гейт {Flight.GateNumber} занят рейсом {busyGate.FlightNumber} " +
                           $"({busyGate.DepartureTime:dd.MM HH:mm} — {busyGate.ArrivalTime:dd.MM HH:mm}).";
            }

            return null;
        }

        private static string DescribeValidationErrors(DbEntityValidationException ex)
        {
            var sb = new StringBuilder();
            foreach (var eve in ex.EntityValidationErrors)
            {
                sb.AppendLine($"Сущность: {eve.Entry.Entity.GetType().Name} (State: {eve.Entry.State})");
                foreach (var ve in eve.ValidationErrors)
                    sb.AppendLine($"  Поле: {ve.PropertyName} — Ошибка: {ve.ErrorMessage}");
            }
            return sb.ToString();
        }
    }
}
using System;
using System.Collections.ObjectModel;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Windows.Input;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    public class TicketSaleViewModel : ViewModelBase
    {
        private const string StatusCancelled = "Отменён";
        private const string StatusCompleted = "Выполнен";
        private const string StatusBoarding = "Посадка";
        private const string TicketRefunded = "Возвращён";

        private readonly IDialogService _dialogs;
        private readonly int? _preselectedFlightId;

        private ObservableCollection<Flight> _flights;
        private Flight _selectedFlight;
        private ObservableCollection<Passenger> _passengers;
        private Passenger _selectedPassenger;

        private string _ticketNumber;
        private string _seatNumber;
        private string _ticketClass = "Эконом";
        private decimal _price;
        private string _status = "Оплачен";

        public TicketSaleViewModel(IDialogService dialogs, int? preselectedFlightId = null)
        {
            _dialogs = dialogs;
            _preselectedFlightId = preselectedFlightId;

            SaveCommand = new RelayCommand(Save, CanSave);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(false));

            LoadFlights();
            LoadPassengers();

            TicketNumber = GenerateTicketNumber();

            if (preselectedFlightId.HasValue)
                SelectedFlight = Flights.FirstOrDefault(f => f.FlightID == preselectedFlightId.Value);
        }

        public event Action<bool> RequestClose;

        public ObservableCollection<Flight> Flights
        {
            get => _flights;
            set => SetProperty(ref _flights, value);
        }

        public Flight SelectedFlight
        {
            get => _selectedFlight;
            set => SetProperty(ref _selectedFlight, value);
        }

        public ObservableCollection<Passenger> Passengers
        {
            get => _passengers;
            set => SetProperty(ref _passengers, value);
        }

        public Passenger SelectedPassenger
        {
            get => _selectedPassenger;
            set => SetProperty(ref _selectedPassenger, value);
        }

        public string TicketNumber { get => _ticketNumber; set => SetProperty(ref _ticketNumber, value); }
        public string SeatNumber { get => _seatNumber; set => SetProperty(ref _seatNumber, value); }
        public string TicketClass { get => _ticketClass; set => SetProperty(ref _ticketClass, value); }
        public decimal Price { get => _price; set => SetProperty(ref _price, value); }
        public string Status { get => _status; set => SetProperty(ref _status, value); }

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        private void LoadFlights()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                // Грузим с Include, чтобы в ComboBox отображать понятную строку "SU1234 SVO → LED".
                // Внимание: в модели Airport1 -- аэропорт ВЫЛЕТА (FK_Flight_DepAirport),
                // а Airport -- аэропорт ПРИЛЁТА (FK_Flight_ArrAirport).
                Flights = new ObservableCollection<Flight>(
                    ctx.Flight
                       .Include(f => f.Airline)
                       .Include(f => f.Airport1)  // аэропорт вылета
                       .Include(f => f.Airport)   // аэропорт прилёта
                       .OrderBy(f => f.DepartureTime)
                       .ToList());
            }
        }

        private void LoadPassengers()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                Passengers = new ObservableCollection<Passenger>(
                    ctx.Passenger.OrderBy(p => p.LastName).ToList());
            }
        }

        /// <summary>
        /// Номер билета. Раньше считался как Count() + 1: после удаления любого билета
        /// номер выдавался повторно, а два одновременно открытых окна получали одинаковый номер.
        /// </summary>
        private string GenerateTicketNumber()
        {
            using (var ctx = new AirportScheduleDBEntities())
            {
                var lastNumber = ctx.Ticket
                                    .Where(t => t.TicketNumber.StartsWith("TK-"))
                                    .OrderByDescending(t => t.TicketNumber)
                                    .Select(t => t.TicketNumber)
                                    .FirstOrDefault();

                int number = 0;
                if (!string.IsNullOrEmpty(lastNumber) && lastNumber.Length > 3)
                    int.TryParse(lastNumber.Substring(3), out number);

                return "TK-" + (number + 1).ToString("D6");
            }
        }

        private bool CanSave()
        {
            return SelectedFlight != null
                && SelectedPassenger != null
                && !string.IsNullOrWhiteSpace(TicketNumber)
                && Price > 0;
        }

        private void Save()
        {
            if (!CanSave()) return;

            using (var ctx = new AirportScheduleDBEntities())
            {
                var flight = ctx.Flight
                                .Include(f => f.Aircraft.AircraftType)
                                .FirstOrDefault(f => f.FlightID == SelectedFlight.FlightID);

                if (flight == null)
                {
                    _dialogs.ShowMessage("Рейс не найден. Обновите список рейсов.");
                    return;
                }

                var error = ValidateSale(ctx, flight);
                if (error != null)
                {
                    _dialogs.ShowMessage(error);
                    return;
                }

                var number = GenerateTicketNumber();
                TicketNumber = number;

                var ticket = new Ticket
                {
                    TicketNumber = number,
                    FlightID = flight.FlightID,
                    PassengerID = SelectedPassenger.PassengerID,
                    SeatNumber = NormalizeSeat(SeatNumber),
                    Class = TicketClass,
                    Price = Price,
                    PurchaseDate = DateTime.Now,
                    Status = Status
                };

                ctx.Ticket.Add(ticket);

                try
                {
                    ctx.SaveChanges();
                }
                catch (DbUpdateException ex)
                {
                    _dialogs.ShowMessage("Не удалось сохранить билет: " + ex.GetBaseException().Message);
                    return;
                }

                // Продажа фиксируется в журнале изменений — администратор и CEO видят историю.
                ChangeService.Log("Продажа билета", "Ticket", ticket.TicketID,
                    $"Билет {number} на рейс {flight.FlightNumber}, пассажир {SelectedPassenger.LastName} {SelectedPassenger.FirstName}, " +
                    $"место {(string.IsNullOrEmpty(ticket.SeatNumber) ? "—" : ticket.SeatNumber)}, класс «{TicketClass}», цена {Price:0.##} руб.");

                _dialogs.ShowMessage($"Билет {number} успешно оформлен.");
            }

            RequestClose?.Invoke(true);
        }

        /// <summary>
        /// Бизнес-проверки продажи:
        /// 1) рейс отменён или выполнен — продавать нельзя;
        /// 2) рейс уже улетел — продавать нельзя, НО статус «Посадка» это правило
        ///    не отменяет посадку ещё идёт и билеты продаются (раньше из-за проверки
        ///    по времени «уже вылетело» писалось даже на рейсах в статусе «Посадка»);
        /// 3) место занято;
        /// 4) места в салоне закончились.
        /// </summary>
        private string ValidateSale(AirportScheduleDBEntities ctx, Flight flight)
        {
            if (flight.Status == StatusCancelled || flight.Status == StatusCompleted)
                return $"Рейс {flight.FlightNumber} имеет статус «{flight.Status}» — продажа билетов невозможна.";

            if (flight.Status != StatusBoarding && flight.DepartureTime <= DateTime.Now)
                return $"Рейс {flight.FlightNumber} уже вылетел ({flight.DepartureTime:dd.MM.yyyy HH:mm}) — продажа билетов невозможна.";

            var seat = NormalizeSeat(SeatNumber);
            if (seat.Length > 0)
            {
                bool seatTaken = ctx.Ticket.Any(t =>
                    t.FlightID == flight.FlightID &&
                    t.SeatNumber == seat &&
                    t.Status != TicketRefunded);

                if (seatTaken)
                    return $"Место {seat} на рейс {flight.FlightNumber} уже занято.";
            }

            // Вместимость салона берём из типа ВС (поля SeatsEconomy/SeatsBusiness до этого не использовались)
            var aircraftType = flight.Aircraft == null ? null : flight.Aircraft.AircraftType;
            if (aircraftType != null)
            {
                int capacity = TicketClass == "Эконом" ? aircraftType.SeatsEconomy : aircraftType.SeatsBusiness;
                if (capacity > 0)
                {
                    int sold = ctx.Ticket.Count(t =>
                        t.FlightID == flight.FlightID &&
                        t.Class == TicketClass &&
                        t.Status != TicketRefunded);

                    if (sold >= capacity)
                        return $"На рейс {flight.FlightNumber} в классе «{TicketClass}» мест больше нет " +
                               $"(вместимость {capacity}, продано {sold}).";
                }
            }

            return null;
        }

        private static string NormalizeSeat(string seatNumber)
        {
            return string.IsNullOrWhiteSpace(seatNumber)
                ? string.Empty
                : seatNumber.Trim().ToUpperInvariant();
        }
    }
}

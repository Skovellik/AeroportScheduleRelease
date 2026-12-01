using AeroportSchedule.Models;
using AeroportSchedule.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.SqlClient;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;

namespace AeroportSchedule.ViewModels
{
    public class ScheduleViewModel : ViewModelBase
    {
        private const string SelectScheduleSql = "SELECT * FROM dbo.vw_FlightSchedule ORDER BY DepartureTime";

        private const string SearchScheduleSql =
            "SELECT * FROM dbo.vw_FlightSchedule " +
            "WHERE LOWER(FlightNumber)  LIKE @p ESCAPE '\\' " +
            "   OR LOWER(DepartureCity) LIKE @p ESCAPE '\\' " +
            "   OR LOWER(ArrivalCity)   LIKE @p ESCAPE '\\' " +
            "   OR LOWER(AirlineName)   LIKE @p ESCAPE '\\' " +
            "ORDER BY DepartureTime";

        /// <summary>
        /// Период автообновления расписания: изменения, одобренные администратором,
        /// появляются в таблице сами — кнопка «Обновить» не нужна.
        /// </summary>
        private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(30);

        private readonly IDialogService _dialogs;
        private readonly DispatcherTimer _autoRefreshTimer;

        private ObservableCollection<vw_FlightSchedule> _flights;
        private vw_FlightSchedule _selectedFlight;
        private string _searchText;
        private int _pendingCount;

        public ScheduleViewModel(IDialogService dialogs)
        {
            _dialogs = dialogs;

            AddFlightCommand = new RelayCommand(AddFlight);
            EditFlightCommand = new RelayCommand(EditFlight, () => SelectedFlight != null);
            ArchiveFlightCommand = new RelayCommand(ArchiveFlight, () => SelectedFlight != null);
            AirportsCommand = new RelayCommand(() => _dialogs.ShowAirports());
            AirlinesCommand = new RelayCommand(() => _dialogs.ShowAirlines());
            AircraftsCommand = new RelayCommand(() => _dialogs.ShowAircrafts());
            PassengersCommand = new RelayCommand(() => _dialogs.ShowPassengers());
            SellTicketCommand = new RelayCommand(SellTicket, () => SelectedFlight != null);
            ModerationCommand = new RelayCommand(OpenModeration);
            ChangeLogCommand = new RelayCommand(OpenChangeLog);

            _autoRefreshTimer = new DispatcherTimer { Interval = AutoRefreshInterval };
            _autoRefreshTimer.Tick += (s, e) => LoadFlights();
            _autoRefreshTimer.Start();
        }

        // ---------- Видимость кнопок по ролям ----------

        public bool IsWorkerOrAdmin => Session.CanEdit;
        public bool IsAdmin => Session.IsAdmin;
        public bool IsJournalVisible => Session.CanSeeJournal;

        /// <summary>Имя и роль текущего пользователя — показывается в шапке окна.</summary>
        public string CurrentUserName =>
            (string.IsNullOrWhiteSpace(Session.FullName) ? Session.Login : Session.FullName)
            + (string.IsNullOrWhiteSpace(Session.RoleName) ? "" : " · " + Session.RoleName);

        public int PendingCount
        {
            get => _pendingCount;
            private set
            {
                if (SetProperty(ref _pendingCount, value))
                    OnPropertyChanged(nameof(ModerationText));
            }
        }

        public string ModerationText =>
            IsAdmin && PendingCount > 0 ? $"Модерация ({PendingCount})" : "Модерация";

        public ObservableCollection<vw_FlightSchedule> Flights
        {
            get => _flights;
            set => SetProperty(ref _flights, value);
        }

        public vw_FlightSchedule SelectedFlight
        {
            get => _selectedFlight;
            set => SetProperty(ref _selectedFlight, value);
        }

        public string SearchText
        {
            get => _searchText;
            set { if (SetProperty(ref _searchText, value)) LoadFlights(); }
        }

        public ICommand AddFlightCommand { get; }
        public ICommand EditFlightCommand { get; }
        public ICommand ArchiveFlightCommand { get; }
        public ICommand AirportsCommand { get; }
        public ICommand AirlinesCommand { get; }
        public ICommand AircraftsCommand { get; }
        public ICommand PassengersCommand { get; }
        public ICommand SellTicketCommand { get; }
        public ICommand ModerationCommand { get; }
        public ICommand ChangeLogCommand { get; }

        public void LoadFlights()
        {
            var text = (SearchText ?? string.Empty).Trim();

            using (var ctx = new AirportScheduleDBEntities())
            {
                List<vw_FlightSchedule> rows;

                if (text.Length == 0)
                {
                    rows = ctx.Database.SqlQuery<vw_FlightSchedule>(SelectScheduleSql).ToList();
                }
                else
                {
                    // Фильтр выполняется на сервере, а не в памяти:
                    // Database.SqlQuery возвращает DbRawSqlQuery, который НЕ является IQueryable,
                    // поэтому Where/OrderBy поверх него уходили в LINQ to Objects (см. отчёт).
                    var pattern = "%" + EscapeLike(text.ToLowerInvariant()) + "%";
                    rows = ctx.Database
                              .SqlQuery<vw_FlightSchedule>(SearchScheduleSql, new SqlParameter("@p", pattern))
                              .ToList();
                }

                Flights = new ObservableCollection<vw_FlightSchedule>(rows);
            }

            UpdatePendingCount();
        }

        private void UpdatePendingCount()
        {
            PendingCount = Session.IsAdmin ? ChangeService.GetPendingCount() : 0;
        }

        private static string EscapeLike(string value)
        {
            return value
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_")
                .Replace("[", "\\[");
        }

        private void AddFlight()
        {
            if (_dialogs.ShowFlightEditor() == true)
                LoadFlights();
        }

        private void EditFlight()
        {
            if (SelectedFlight == null) return;
            if (_dialogs.ShowFlightEditor(SelectedFlight.FlightID) == true)
                LoadFlights();
        }

        /// <summary>
        /// «Отправить в архив». Запись о рейсе никогда не удаляется физически:
        /// работник отправляет заявку на модерацию, администратор переносит в архив
        /// напрямую после тех же проверок (нельзя архивировать рейс с действующими билетами).
        /// </summary>
        private void ArchiveFlight()
        {
            if (SelectedFlight == null) return;

            if (Session.IsWorker)
            {
                if (!_dialogs.Confirm($"Отправить рейс {SelectedFlight.FlightNumber} на рассмотрение администратору?"))
                    return;

                ChangeService.SubmitArchive(SelectedFlight.FlightID, SelectedFlight.FlightNumber);
                _dialogs.ShowMessage(
                    $"Рейс {SelectedFlight.FlightNumber} отправлен на модерацию.\n" +
                    "Администратор проверит заявку и перенесёт запись в архив — после этого рейс исчезнет из основного списка.");
                return;
            }

            if (!_dialogs.Confirm($"Перенести рейс {SelectedFlight.FlightNumber} в архив?"))
                return;

            var error = ChangeService.ArchiveFlightDirect(SelectedFlight.FlightID, SelectedFlight.FlightNumber);
            if (error != null)
            {
                _dialogs.ShowMessage(error);
                return;
            }

            _dialogs.ShowMessage($"Рейс {SelectedFlight.FlightNumber} перенесён в архив.");
            SelectedFlight = null;
            LoadFlights();
        }

        private void OpenModeration()
        {
            _dialogs.ShowModeration();
            UpdatePendingCount();
        }

        private void OpenChangeLog()
        {
            _dialogs.ShowChangeLog();
        }

        private void SellTicket()
        {
            if (SelectedFlight == null) return;
            _dialogs.ShowTicketSale(SelectedFlight.FlightID);
            // Билет оформлен — обновляем список сразу, не дожидаясь таймера.
            LoadFlights();
        }
    }
}

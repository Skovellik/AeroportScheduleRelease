using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    public class ModerationViewModel : ViewModelBase
    {
        public static readonly string[] AllStatusFilters =
            { "На рассмотрении", "Одобрено", "Отклонено", "Все" };

        private readonly DispatcherTimer _refreshTimer;

        private ObservableCollection<ChangeRequestInfo> _requests;
        private ChangeRequestInfo _selectedRequest;
        private string _statusFilter = "На рассмотрении";
        private string _reviewComment = "";

        public ModerationViewModel()
        {
            ApproveCommand = new RelayCommand(Approve, () => CanDecide());
            RejectCommand = new RelayCommand(Reject, () => CanDecide());

            // Пока окно открыто, заявки подхватываются автоматически —
            // работник мог отправить новую, пока администратор читает старую.
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _refreshTimer.Tick += (s, e) => Reload();
            _refreshTimer.Start();
        }

        public ObservableCollection<ChangeRequestInfo> Requests
        {
            get => _requests;
            set => SetProperty(ref _requests, value);
        }

        public ChangeRequestInfo SelectedRequest
        {
            get => _selectedRequest;
            set => SetProperty(ref _selectedRequest, value);
        }

        public string StatusFilter
        {
            get => _statusFilter;
            set { if (SetProperty(ref _statusFilter, value)) Reload(); }
        }

        public string ReviewComment
        {
            get => _reviewComment;
            set => SetProperty(ref _reviewComment, value);
        }

        public string[] StatusFilterOptions => AllStatusFilters;

        public ICommand ApproveCommand { get; }
        public ICommand RejectCommand { get; }

        public void Reload()
        {
            Requests = new ObservableCollection<ChangeRequestInfo>(ChangeService.GetRequests(_statusFilter));
        }

        private bool CanDecide()
        {
            return SelectedRequest != null && SelectedRequest.Status == "На рассмотрении";
        }

        private void Approve()
        {
            if (!CanDecide()) return;

            var req = SelectedRequest;
            var error = ChangeService.Approve(req.RequestID);

            if (error != null)
            {
                MessageBox.Show(error, "Модерация", MessageBoxButton.OK, MessageBoxImage.Warning);
                Reload();
                return;
            }

            MessageBox.Show($"Заявка #{req.RequestID} одобрена: изменения внесены в расписание.",
                            "Модерация", MessageBoxButton.OK, MessageBoxImage.Information);
            Reload();
        }

        private void Reject()
        {
            if (!CanDecide()) return;

            var req = SelectedRequest;
            ChangeService.Reject(req.RequestID, ReviewComment);
            ReviewComment = "";

            MessageBox.Show($"Заявка #{req.RequestID} отклонена.",
                            "Модерация", MessageBoxButton.OK, MessageBoxImage.Information);
            Reload();
        }
    }
}

using System;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using AeroportSchedule.Services;

namespace AeroportSchedule.ViewModels
{
    public class ChangeLogViewModel : ViewModelBase
    {
        private const int MaxEntries = 200;

        private readonly DispatcherTimer _refreshTimer;
        private ObservableCollection<LogEntry> _entries;

        public ChangeLogViewModel()
        {
            // Журнал тоже обновляется сам: новые записи появляются без перезапуска окна.
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _refreshTimer.Tick += (s, e) => Load();
            _refreshTimer.Start();
        }

        public ObservableCollection<LogEntry> Entries
        {
            get => _entries;
            set => SetProperty(ref _entries, value);
        }

        public void Load()
        {
            Entries = new ObservableCollection<LogEntry>(ChangeService.GetLog(MaxEntries));
        }
    }
}

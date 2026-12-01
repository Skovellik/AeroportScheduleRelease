using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace AeroportSchedule
{
    /// <summary>
    /// Логика взаимодействия для App.xaml
    /// </summary>
    public partial class App : Application
    {
        private Views.LoginWindow _login;
        private ScheduleWindow _main;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Глобальный перехват необработанных исключений.
            // Важно: сообщение показываем пользователю, полный стек пишем в файл,
            // иначе ошибка теряется бесследно.
            DispatcherUnhandledException += OnDispatcherUnhandledException;

            // Авторизация: сначала окно входа, затем главное окно.
            // StartupUri в App.xaml убран — вход обязателен для любой роли.
            // Окно входа показываем как обычное окно (не модальный диалог): оно живёт,
            // пока не откроется главное. Если бы окно входа оставалось MainWindow и
            // закрывалось раньше, WPF считал бы работу завершённой и приложение
            // молча закрывалось сразу после входа.
            ShowLogin();
        }

        private void ShowLogin()
        {
            _login = new Views.LoginWindow();
            _login.LoginSucceeded += OnLoginSucceeded;
            _login.Closed += OnLoginWindowClosed;
            _login.Show();

            Application.Current.MainWindow = _login;
        }

        private void OnLoginSucceeded(object sender, EventArgs e)
        {
            try
            {
                _main = new ScheduleWindow();
                _main.Show();

                // Главное окно становится MainWindow ДО закрытия окна входа —
                // именно это удерживает приложение от немедленного завершения.
                Application.Current.MainWindow = _main;
                _main.Closed += OnMainWindowClosed;
            }
            catch (Exception ex)
            {
                LogError(ex);
                MessageBox.Show("Не удалось открыть главное окно:\n" + ex.Message +
                                "\n\nПодробности записаны в журнал приложения.",
                                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            // Главное окно уже открыто — теперь окно входа можно убрать.
            _login.Close();
        }

        /// <summary>
        /// Смена пользователя: открывает новое окно входа и закрывает главное окно
        /// со всеми открытыми дочерними окнами. После повторного входа приложение
        /// работает с новой учётной записью.
        /// </summary>
        public void SwitchToLogin()
        {
            _login = new Views.LoginWindow();
            _login.LoginSucceeded += OnLoginSucceeded;
            _login.Closed += OnLoginWindowClosed;
            _login.Show();

            Application.Current.MainWindow = _login;

            // Сначала убираем главное окно (снятая подписка не даёт закрыть всё приложение),
            // затем закрываем все оставшиеся дочерние окна (справочники, продажи и т.п.).
            if (_main != null)
            {
                _main.Closed -= OnMainWindowClosed;
                _main.Close();
                _main = null;
            }

            foreach (Window window in Application.Current.Windows)
            {
                if (window != _login)
                    window.Close();
            }
        }

        private void OnMainWindowClosed(object sender, EventArgs e)
        {
            // Приложение живёт, пока открыто главное окно расписания.
            Shutdown();
        }

        private void OnLoginWindowClosed(object sender, EventArgs e)
        {
            // Пользователь закрыл окно входа, так и не войдя (крестик) —
            // приложение завершается. Если вход уже выполнен, MainWindow —
            // окно расписания, и закрывать приложение не нужно.
            if (_main == null || Application.Current.MainWindow != _main)
                Shutdown();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogError(e.Exception);

            MessageBox.Show("Произошла ошибка:\n" + e.Exception.Message +
                            "\n\nПодробности записаны в журнал приложения.",
                            "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);

            e.Handled = true;
        }

        private static void LogError(Exception ex)
        {
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AeroportSchedule");

                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "errors.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
            }
            catch
            {
                // журнал не должен ломать приложение
            }
        }
    }
}

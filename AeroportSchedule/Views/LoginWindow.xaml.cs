using System;
using System.Windows;
using AeroportSchedule.Services;

namespace AeroportSchedule.Views
{
    public partial class LoginWindow : Window
    {
        private readonly AuthService _auth = new AuthService();

        /// <summary>
        /// Возникает после успешной авторизации. Окно не закрывает само себя —
        /// это делает App после того, как откроет главное окно.
        /// </summary>
        public event EventHandler LoginSucceeded;

        public LoginWindow()
        {
            InitializeComponent();
        }

        private void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            var result = _auth.Login(LoginBox.Text, PasswordBox.Password);
            if (!result.Success)
            {
                MessageBox.Show(result.Error, "Вход в систему", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Сообщаем App об успехе. Окно остаётся открытым, пока App не откроет
            // главное окно и не назначит его MainWindow — иначе приложение
            // завершается раньше времени.
            LoginSucceeded?.Invoke(this, EventArgs.Empty);
        }
    }
}

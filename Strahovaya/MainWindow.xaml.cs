using Strahovaya;
using System;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Strahovaya.Models;
using System.Windows.Controls;

namespace Strahovaya
{
    public partial class MainWindow : Window
    {
        // Подключение задаём прямо в коде этого окна
        private const string Cs =
            "Data Source=stud-mssql.sttec.yar.ru,38325;" +
            "Initial Catalog=user141_db;" +
            "User ID=user141_db;" +
            "Password=user141;" +
            "Encrypt=True;TrustServerCertificate=True;" +
            "MultipleActiveResultSets=True";

        private bool _busy;

        public MainWindow()
        {
            InitializeComponent();
            LoginBox.Focus();
        }

        private async void SignInBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetBusy(true);
            ShowError(null);

            var login = LoginBox.Text?.Trim();
            var password = PasswordBox.Password;

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                ShowError("Введите логин и пароль.");
                SetBusy(false);
                return;
            }

            try
            {
                var user = await AuthenticateAsync(login, password);
                if (user == null)
                {
                    ShowError("Неверный логин или пароль.");
                    return;
                }

                // Разветвление по ролям
                Window next = user.Role.Equals("Администратор", StringComparison.OrdinalIgnoreCase)
                              ? (Window)new AdminWindow(user)
                              : new EmployeeWindow(user);

                next.Show();
                Application.Current.MainWindow = next;
                Close();
            }
            catch (Exception ex)
            {
                ShowError("Ошибка подключения к базе данных.\n" + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task<AuthenticatedUser> AuthenticateAsync(string login, string password)
        {
            using (var conn = new SqlConnection(Cs))
            using (var cmd = conn.CreateCommand())
            {
                await conn.OpenAsync();

                cmd.CommandText = @"
SELECT TOP 1
    s.id,
    s.login,
    (ISNULL(s.familia,'') + ' ' + ISNULL(s.name,'') + ' ' + ISNULL(s.otchestvo,'')) AS full_name,
    r.name AS role
FROM kurs_sotrudniki s
LEFT JOIN kurs_roli r ON r.id = s.rol
WHERE s.login = @login AND s.password = @password;";

                cmd.Parameters.AddWithValue("@login", login);
                cmd.Parameters.AddWithValue("@password", password);

                using (var rd = await cmd.ExecuteReaderAsync())
                {
                    if (!await rd.ReadAsync()) return null;

                    return new AuthenticatedUser
                    {
                        Id = rd.GetInt32(rd.GetOrdinal("id")),
                        Login = rd.GetString(rd.GetOrdinal("login")),
                        FullName = (rd["full_name"]?.ToString() ?? "").Trim(),
                        Role = (rd["role"]?.ToString() ?? "Сотрудник").Trim()
                    };
                }
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            SignInBtn.IsEnabled = !busy;
            BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowError(string msg)
        {
            ErrorText.Text = msg ?? "";
            ErrorText.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
using System;
using System.Data.SqlClient;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace Strahovaya
{
    public partial class AddEmployeeDialog : Window
    {
        private readonly string _cs;

        public AddEmployeeDialog(string connectionString)
        {
            InitializeComponent();
            _cs = connectionString ?? throw new ArgumentNullException("connectionString");
        }

        private async void Ok_Click(object sender, RoutedEventArgs e)
        {
            var familia = TbFamilia.Text != null ? TbFamilia.Text.Trim() : null;
            var name = TbName.Text != null ? TbName.Text.Trim() : null;
            var otch = TbOtch.Text != null ? TbOtch.Text.Trim() : null;
            var phone = TbPhone.Text != null ? TbPhone.Text.Trim() : null;
            var addr = TbAddress.Text != null ? TbAddress.Text.Trim() : null;
            var login = TbLogin.Text != null ? TbLogin.Text.Trim() : null;
            var password = TbPassword.Password != null ? TbPassword.Password.Trim() : null;

            // Валидации
            if (!ValidateName(familia)) { MessageBox.Show("Фамилия: только буквы, дефис и пробел."); return; }
            if (!ValidateName(name)) { MessageBox.Show("Имя: только буквы, дефис и пробел."); return; }
            if (!string.IsNullOrWhiteSpace(otch) && !ValidateName(otch)) { MessageBox.Show("Отчество: только буквы, дефис и пробел."); return; }
            if (!ValidatePhone(phone, out string normalizedPhone)) { MessageBox.Show("Телефон: введите в формате +7XXXXXXXXXX или 8XXXXXXXXXX."); return; }
            if (string.IsNullOrWhiteSpace(login)) { MessageBox.Show("Введите логин."); return; }
            if (string.IsNullOrWhiteSpace(password)) { MessageBox.Show("Введите пароль."); return; }

            bool unique = await IsLoginUniqueAsync(login);
            if (!unique)
            {
                MessageBox.Show("Такой логин уже существует.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_sotrudniki (familia,name,otchestvo,telefone,adress,login,password,rol)
VALUES (@f,@n,@o,@t,@a,@l,@p,@r);";
                    cmd.Parameters.AddWithValue("@f", (object)familia ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@n", (object)name ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@o", string.IsNullOrWhiteSpace(otch) ? (object)DBNull.Value : otch);
                    cmd.Parameters.AddWithValue("@t", (object)normalizedPhone ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@a", string.IsNullOrWhiteSpace(addr) ? (object)DBNull.Value : addr);
                    cmd.Parameters.AddWithValue("@l", (object)login ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@p", (object)password ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@r", 2); // по умолчанию "Сотрудник"
                    await cmd.ExecuteNonQueryAsync();
                }
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка добавления сотрудника: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static bool ValidateName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            // только буквы, пробел, дефис
            return Regex.IsMatch(s, @"^[A-Za-zА-Яа-яЁё\- ]+$");
        }

        private static bool ValidatePhone(string s, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            // Оставляем только цифры
            string digits = Regex.Replace(s, "[^0-9]", "");
            if (digits.Length == 11)
            {
                if (digits.StartsWith("8")) digits = "7" + digits.Substring(1);
                if (digits.StartsWith("7"))
                {
                    normalized = "+" + digits;
                    return true;
                }
            }
            return false;
        }

        private async Task<bool> IsLoginUniqueAsync(string login)
        {
            try
            {
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = "SELECT COUNT(*) FROM kurs_sotrudniki WHERE login = @l";
                    cmd.Parameters.AddWithValue("@l", login);
                    var cnt = (int)await cmd.ExecuteScalarAsync();
                    return cnt == 0;
                }
            }
            catch
            {
                // если что-то пошло не так, считаем не уникальным, чтобы не допустить дубль
                return false;
            }
        }

        private void PickAddress_Click(object sender, RoutedEventArgs e)
        {
            var win = new SelectAddressWindow();
            win.Owner = this;
            if (win.ShowDialog() == true)
            {
                TbAddress.Text = win.SelectedAddress;
            }
        }
    }
}
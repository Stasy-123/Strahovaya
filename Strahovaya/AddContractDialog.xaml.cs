using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Strahovaya
{
    public partial class AddContractDialog : Window
    {
        public class NewContractData
        {
            public int ClientId { get; set; }
            public DateTime Start { get; set; }
            public DateTime End { get; set; }
            public int TariffId { get; set; }
            public decimal BaseRate { get; set; }
            public decimal Coefficient { get; set; }
            public decimal Premium { get; set; }
            public decimal SumIns { get; set; }
            public int ObjectId { get; set; }
        }

        
        public class TariffCoeffItem
        {
            public decimal Value { get; set; }
            public string Name { get; set; }
        }

        public class ExistingObjectItem
        {
            public int Id { get; set; }
            public string Title { get; set; }
        }

        private readonly string _cs;
        private readonly EmployeeWindow.ClientItem _client; // может быть null (если открыли из тарифа)
        private readonly List<EmployeeWindow.TariffItem> _tariffs;
        private readonly CultureInfo _ru = CultureInfo.GetCultureInfo("ru-RU");

        private int? _selectedClientId; // выбранный клиент в режиме выбора
        private List<EmployeeWindow.ClientItem> _clientsPick = new List<EmployeeWindow.ClientItem>(); // список для выбора

        public NewContractData Result { get; private set; }

        public AddContractDialog(EmployeeWindow.ClientItem client,
                                 IEnumerable<EmployeeWindow.TariffItem> tariffs,
                                 string connectionString,
                                 int? preselectedTariffId = null)
        {
            InitializeComponent();

            _client = client; // допускаем null
            _tariffs = (tariffs ?? Enumerable.Empty<EmployeeWindow.TariffItem>()).ToList();
            _cs = connectionString ?? throw new ArgumentNullException("connectionString");

            // Даты
            DpStart.SelectedDate = DateTime.Today;
            DpEnd.SelectedDate = DateTime.Today.AddYears(1);

            // Тариф
            CbTariff.ItemsSource = _tariffs;
            if (preselectedTariffId.HasValue)
                CbTariff.SelectedValue = preselectedTariffId.Value;
            else if (_tariffs.Count > 0)
                CbTariff.SelectedIndex = 0;

            TbPremium.Text = "0";

            // Режим клиента
            if (_client != null)
            {
                // фиксированный клиент
                PanelFixedClient.Visibility = Visibility.Visible;
                PanelPickClient.Visibility = Visibility.Collapsed;
                TbClient.Text = _client.Fio + " (ID " + _client.Id + ")";
                _selectedClientId = _client.Id;

                Loaded += async delegate
                {
                    var baseRate = SelectedTariff != null ? SelectedTariff.BazovayaStavka : 0m;
                    TbBaseRate.Text = baseRate.ToString("N4", _ru);
                    if (SelectedTariff != null)
                        await LoadTariffCoeffsAsync(SelectedTariff.Id);

                    await LoadExistingObjectsAsync(_client.Id);

                    ObjectMode_Refresh();
                    RecalcSumIns();
                };
            }
            else
            {
                // выбор клиента
                PanelFixedClient.Visibility = Visibility.Collapsed;
                PanelPickClient.Visibility = Visibility.Visible;

                Loaded += async delegate
                {
                    await LoadClientsPickAsync(null);

                    var baseRate = SelectedTariff != null ? SelectedTariff.BazovayaStavka : 0m;
                    TbBaseRate.Text = baseRate.ToString("N4", _ru);
                    if (SelectedTariff != null)
                        await LoadTariffCoeffsAsync(SelectedTariff.Id);

                    ObjectMode_Refresh();
                    RecalcSumIns();
                };
            }

            // Подписки
            RbObjExisting.Checked += ObjectMode_Checked;
            RbObjNew.Checked += ObjectMode_Checked;

            Result = new NewContractData();
        }

        private EmployeeWindow.TariffItem SelectedTariff
        {
            get { return CbTariff.SelectedItem as EmployeeWindow.TariffItem; }
        }

        // Загрузка клиентов для выбора
        private async Task LoadClientsPickAsync(string search)
        {
            try
            {
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    if (string.IsNullOrWhiteSpace(search))
                    {
                        cmd.CommandText = @"
SELECT TOP 200 id, familia, name, otchestvo, data_rozhdenia, telefone, inn, adress
FROM kurs_klienty
ORDER BY familia, name";
                    }
                    else
                    {
                        cmd.CommandText = @"
SELECT TOP 200 id, familia, name, otchestvo, data_rozhdenia, telefone, inn, adress
FROM kurs_klienty
WHERE familia LIKE @q OR name LIKE @q OR otchestvo LIKE @q
OR inn = @qExact OR telefone LIKE @q
ORDER BY familia, name";
                        cmd.Parameters.AddWithValue("@q", "%" + search + "%");
                        cmd.Parameters.AddWithValue("@qExact", search);
                    }

                     var list = new List<EmployeeWindow.ClientItem>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var c = new EmployeeWindow.ClientItem();
                            c.Id = rd.GetInt32(0);
                            c.Familia = rd["familia"] == DBNull.Value ? null : rd["familia"].ToString();
                            c.Name = rd["name"] == DBNull.Value ? null : rd["name"].ToString();
                            c.Otchestvo = rd["otchestvo"] == DBNull.Value ? null : rd["otchestvo"].ToString();
                            c.DataRozhdenia = rd.IsDBNull(4) ? (DateTime?)null : rd.GetDateTime(4);
                            c.Phone = rd["telefone"] == DBNull.Value ? null : rd["telefone"].ToString();
                            c.Inn = rd["inn"] == DBNull.Value ? null : rd["inn"].ToString();
                            c.Address = rd["adress"] == DBNull.Value ? null : rd["adress"].ToString();
                            list.Add(c);
                        }
                    }

                    _clientsPick = list;
                    CbClient.ItemsSource = _clientsPick;
                    if (_clientsPick.Count > 0)
                    {
                        CbClient.SelectedIndex = 0;
                        _selectedClientId = _clientsPick[0].Id;
                        await LoadExistingObjectsAsync(_selectedClientId.Value);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки списка клиентов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ClientSearch_Click(object sender, RoutedEventArgs e)
        {
            await LoadClientsPickAsync(TbClientSearch.Text == null ? null : TbClientSearch.Text.Trim());
        }

        private async void CbClient_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var c = CbClient.SelectedItem as EmployeeWindow.ClientItem;
            _selectedClientId = c != null ? (int?)c.Id : null;
            if (_selectedClientId.HasValue)
            {
                await LoadExistingObjectsAsync(_selectedClientId.Value);
                ObjectMode_Refresh();
            }
        }

        // Загрузка объектов клиента
        private async Task LoadExistingObjectsAsync(int clientId)
        {
            try
            {
                var items = new List<ExistingObjectItem>();
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
SELECT DISTINCT o.id, o.name
FROM kurs_dogovory d
JOIN kurs_obyekty_strahovania o ON o.id = d.object_strahovania
WHERE d.klient = @client
ORDER BY o.name";
                    cmd.Parameters.AddWithValue("@client", clientId);

                   
    
                using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var itm = new ExistingObjectItem();
                            itm.Id = rd.GetInt32(0);
                            itm.Title = rd.IsDBNull(1) ? "Объект " + rd.GetInt32(0) : rd.GetString(1);
                            items.Add(itm);
                        }
                    }
                }

                CbExistingObjects.ItemsSource = items;
                if (items.Count > 0) CbExistingObjects.SelectedIndex = 0;

                RbObjExisting.IsEnabled = items.Count > 0;
                if (items.Count == 0)
                {
                    RbObjExisting.IsChecked = false;
                    RbObjNew.IsChecked = true;
                }
                ObjectMode_Refresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки объектов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                RbObjExisting.IsEnabled = false;
                RbObjExisting.IsChecked = false;
                RbObjNew.IsChecked = true;
                ObjectMode_Refresh();
            }
        }

        // Коэффициенты тарифа
        private async Task LoadTariffCoeffsAsync(int tariffId)
        {
            try
            {
                var list = new List<TariffCoeffItem>();
                list.Add(new TariffCoeffItem { Name = "Без коэффициента", Value = 1.0000m });

                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
SELECT tk.name, k.koefficient
FROM kurs_tarifnyy_koefficient k
LEFT JOIN kurs_tip_koefficienta tk ON tk.id = k.tip
WHERE k.tarif = @tariff
ORDER BY tk.name";
                    cmd.Parameters.AddWithValue("@tariff", tariffId);

                    
    
                using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var name = rd.IsDBNull(0) ? "Коэффициент" : rd.GetString(0);
                            var val = rd.GetDecimal(1);
                            list.Add(new TariffCoeffItem { Name = name, Value = val });
                        }
                    }
                }

                CbCoeff.ItemsSource = list;
                CbCoeff.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки коэффициентов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                CbCoeff.ItemsSource = new TariffCoeffItem[] { new TariffCoeffItem { Name = "Без коэффициента", Value = 1.0000m } };
                CbCoeff.SelectedIndex = 0;
            }
        }

        private void ObjectMode_Checked(object sender, RoutedEventArgs e)
        {
            ObjectMode_Refresh();
        }

        private void ObjectMode_Refresh()
        {
            if (RbObjNew == null || SpNewObject == null || CbExistingObjects == null) return;

            var newMode = RbObjNew.IsChecked == true;
            SpNewObject.Visibility = newMode ? Visibility.Visible : Visibility.Collapsed;
            CbExistingObjects.IsEnabled = !newMode;
        }

        private async void CbTariff_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var baseRate = SelectedTariff != null ? SelectedTariff.BazovayaStavka : 0m;
            TbBaseRate.Text = baseRate.ToString("N4", _ru);

            if (SelectedTariff != null)
                await LoadTariffCoeffsAsync(SelectedTariff.Id);

            RecalcSumIns();
        }

        private void CbCoeff_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RecalcSumIns();
        }

        private void TbPremium_TextChanged(object sender, TextChangedEventArgs e)
        {
            RecalcSumIns();
        }

        private decimal GetSelectedCoeff()
        {
            var it = CbCoeff.SelectedItem as TariffCoeffItem;
            return it != null ? it.Value : 1.0m;
        }

        private void RecalcSumIns()
        {
            var baseRate = SelectedTariff != null ? SelectedTariff.BazovayaStavka : 0m;
            var coeff = GetSelectedCoeff();

            if (baseRate <= 0m || coeff <= 0m)
            {
                TbSumIns.Text = "0";
                return;
            }

            var sum = baseRate * coeff;
            TbSumIns.Text = sum.ToString("N2", _ru);
        }

        private async Task<int> CreateInsuranceObjectAsync()
        {
            var name = TbObjName.Text != null ? TbObjName.Text.Trim() : null;

            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("Введите название объекта.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 0;
            }

            try
            {
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_obyekty_strahovania (name)
VALUES (@name);
SELECT CAST(SCOPE_IDENTITY() AS int);";
                    cmd.Parameters.AddWithValue("@name", (object)name ?? DBNull.Value);

                 

                                    var newId = (int)await cmd.ExecuteScalarAsync();
                    return newId;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка создания объекта: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return 0;
            }
        }

        private async void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (DpStart.SelectedDate == null || DpEnd.SelectedDate == null)
            {
                MessageBox.Show("Заполните даты.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (SelectedTariff == null)
            {
                MessageBox.Show("Выберите тариф.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            decimal premium;
            if (!decimal.TryParse(TbPremium.Text != null ? TbPremium.Text.Trim() : null, NumberStyles.Number, _ru, out premium))
            {
                MessageBox.Show("Введите корректную премию.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var baseRate = SelectedTariff.BazovayaStavka;
            var coeff = GetSelectedCoeff();
            if (baseRate <= 0m || coeff <= 0m)
            {
                MessageBox.Show("Базовая ставка и коэффициент должны быть > 0.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var sumIns = baseRate * coeff;

            // Клиент: фиксированный или выбранный
            var clientId = _client != null ? _client.Id : (_selectedClientId.HasValue ? _selectedClientId.Value : 0);
            if (clientId <= 0)
            {
                MessageBox.Show("Выберите клиента.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int objectId;
            if (RbObjExisting.IsChecked == true)
            {
                if (CbExistingObjects.SelectedValue == null)
                {
                    MessageBox.Show("Выберите объект страхования.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                objectId = (int)CbExistingObjects.SelectedValue;
            }
            else
            {
                objectId = await CreateInsuranceObjectAsync();
                if (objectId <= 0) return;
            }

            Result = new NewContractData
            {
                ClientId = clientId,
                Start = DpStart.SelectedDate.Value,
                End = DpEnd.SelectedDate.Value,
                TariffId = SelectedTariff.Id,
                BaseRate = baseRate,
                Coefficient = coeff,
                Premium = premium,
                SumIns = sumIns,
                ObjectId = objectId
            };

            DialogResult = true;
            Close();
        }
    }
}
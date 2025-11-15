using System;
using System.Data;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Strahovaya
{
    public partial class AddClaimDialog : Window
    {
        public class NewClaimData
        {
            public int ContractId { get; set; }
            public DateTime DateEvent { get; set; }
            public int RiskId { get; set; }
            public decimal Claimed { get; set; }
            public decimal Paid { get; set; }
        }

        private readonly string _cs;
        private readonly EmployeeWindow.ClientItem _client;
        private readonly List<EmployeeWindow.ContractRow> _contracts;
        private readonly CultureInfo _ru = CultureInfo.GetCultureInfo("ru-RU");

        public NewClaimData Result { get; private set; }

        public AddClaimDialog(EmployeeWindow.ClientItem client,
                              IEnumerable<EmployeeWindow.ContractRow> clientContracts,
                              int? preselectedContractId,
                              string connectionString)
        {
            InitializeComponent();

            _client = client ?? throw new ArgumentNullException(nameof(client));
            _contracts = (clientContracts ?? Enumerable.Empty<EmployeeWindow.ContractRow>()).ToList();
            _cs = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

            TbClient.Text = $"{client.Fio} (ID {client.Id})";
            DpEventDate.SelectedDate = DateTime.Today;

            CbContract.ItemsSource = _contracts;
            if (preselectedContractId.HasValue)
                CbContract.SelectedValue = preselectedContractId.Value;
            else if (_contracts.Count > 0)
                CbContract.SelectedIndex = 0;

            // Подписки после инициализации
            RbRiskExisting.Checked += RiskMode_Checked;
            RbRiskNew.Checked += RiskMode_Checked;

            Loaded += async (_, __) =>
            {
                await ReloadRisksForCurrentContractAsync();
                RiskMode_Refresh();
            };

            Result = new NewClaimData();
        }

        private async Task ReloadRisksForCurrentContractAsync()
        {
            var contractId = (int?)CbContract.SelectedValue;
            if (contractId == null)
            {
                CbRisk.ItemsSource = null;
                return;
            }

            try
            {
                var risks = new List<RiskItem>();
                using (var conn = new SqlConnection(_cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
SELECT DISTINCT r.id, r.name
FROM kurs_dogovory d
JOIN kurs_tarif t ON t.id = d.tarif
JOIN kurs_produkt_vid_riska pr ON pr.product = t.product
JOIN kurs_vidy_riska r ON r.id = pr.risk
WHERE d.id = @dog
  AND r.dostup = 1
ORDER BY r.name;";
                    cmd.Parameters.AddWithValue("@dog", contractId.Value);

                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            risks.Add(new RiskItem
                            {
                                Id = rd.GetInt32(0),
                                Name = rd.IsDBNull(1) ? $"Риск {rd.GetInt32(0)}" : rd.GetString(1)
                            });
                        }
                    }
                }

                CbRisk.ItemsSource = risks;
                if (risks.Count > 0) CbRisk.SelectedIndex = 0;

                if (risks.Count == 0)
                {
                    RbRiskExisting.IsChecked = false;
                    RbRiskNew.IsChecked = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки рисков: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                CbRisk.ItemsSource = null;
                RbRiskExisting.IsChecked = false;
                RbRiskNew.IsChecked = true;
            }
        }

        private class RiskItem
        {
            public int Id { get; set; }
            public string Name { get; set; }
        }

        private async Task<int?> GetProductIdByContractAsync(int contractId)
        {
            using (var conn = new SqlConnection(_cs))
            using (var cmd = conn.CreateCommand())
            {
                await conn.OpenAsync();
                cmd.CommandText = @"
SELECT t.product
FROM kurs_dogovory d
JOIN kurs_tarif t ON t.id = d.tarif
WHERE d.id = @dog;";
                cmd.Parameters.AddWithValue("@dog", contractId);
                var obj = await cmd.ExecuteScalarAsync();
                if (obj == null || obj == DBNull.Value) return null;
                return Convert.ToInt32(obj);
            }
        }

        private async Task<int> CreateNewRiskAndLinkAsync(int productId, string riskName, string coverage)
        {
            using (var conn = new SqlConnection(_cs))
            using (var cmd = conn.CreateCommand())
            {
                await conn.OpenAsync();
                using (var tx = conn.BeginTransaction())
                {
                    cmd.Transaction = tx;

                    // 1) создаём новый риск с dostup = 0 (tinyint)
                    cmd.CommandText = @"
INSERT INTO kurs_vidy_riska (name, usloviya_pokrytia, dostup)
VALUES (@name, @cond, @dostup);
SELECT CAST(SCOPE_IDENTITY() AS int);";
                    cmd.Parameters.Clear();
                    cmd.Parameters.AddWithValue("@name", (object)riskName ?? DBNull.Value);
                    if (string.IsNullOrWhiteSpace(coverage))
                        cmd.Parameters.AddWithValue("@cond", DBNull.Value);
                    else
                        cmd.Parameters.AddWithValue("@cond", coverage);

                    var pDostup = cmd.Parameters.Add("@dostup", SqlDbType.TinyInt);
                    pDostup.Value = (byte)0;

                    var newRiskId = (int)await cmd.ExecuteScalarAsync();

                    // 2) привязываем к продукту (если ещё не привязан)
                    cmd.CommandText = @"
IF NOT EXISTS (SELECT 1 FROM kurs_produkt_vid_riska WHERE product = @product AND risk = @risk)
    INSERT INTO kurs_produkt_vid_riska (product, risk) VALUES (@product, @risk);";
                    cmd.Parameters.Clear();
                    cmd.Parameters.AddWithValue("@product", productId);
                    cmd.Parameters.AddWithValue("@risk", newRiskId);
                    await cmd.ExecuteNonQueryAsync();

                    tx.Commit();
                    return newRiskId;
                }
            }
        }

        private void RiskMode_Checked(object sender, RoutedEventArgs e) => RiskMode_Refresh();

        private void RiskMode_Refresh()
        {
            if (RbRiskNew == null || SpNewRisk == null || CbRisk == null) return;

            var useNew = RbRiskNew.IsChecked == true;
            SpNewRisk.Visibility = useNew ? Visibility.Visible : Visibility.Collapsed;
            CbRisk.IsEnabled = !useNew;
        }

        private async void CbContract_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            await ReloadRisksForCurrentContractAsync();
            RiskMode_Refresh();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            _ = SaveAsync(); // fire-and-forget с внутренним try/catch
        }

        private async Task SaveAsync()
        {
            var contractId = (int?)CbContract.SelectedValue;
            if (contractId == null)
            {
                MessageBox.Show("Выберите договор.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (DpEventDate.SelectedDate == null)
            {
                MessageBox.Show("Укажите дату события.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int riskId;
            if (RbRiskExisting.IsChecked == true)
            {
                if (CbRisk.SelectedValue == null)
                {
                    MessageBox.Show("Выберите риск из списка.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                riskId = (int)CbRisk.SelectedValue;
            }
            else
            {
                var name = TbNewRiskName.Text?.Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    MessageBox.Show("Введите название риска.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var cond = TbNewRiskCond.Text?.Trim();

                try
                {
                    var productId = await GetProductIdByContractAsync(contractId.Value);
                    if (productId == null)
                    {
                        MessageBox.Show("Не удалось определить продукт договора.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    riskId = await CreateNewRiskAndLinkAsync(productId.Value, name, cond);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка создания риска: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            var culture = _ru;
            if (!decimal.TryParse(TbClaimed.Text?.Trim(), NumberStyles.Number, culture, out var claimed))
            {
                MessageBox.Show("Введите корректную сумму (заявлено).", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(TbPaid.Text?.Trim(), NumberStyles.Number, culture, out var paid))
            {
                MessageBox.Show("Введите корректную сумму (выплачено).", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Result = new NewClaimData
            {
                ContractId = contractId.Value,
                DateEvent = DpEventDate.SelectedDate.Value,
                RiskId = riskId,
                Claimed = claimed,
                Paid = paid
            };

            DialogResult = true;
            Close();
        }

        private class RiskItemComparer : IEqualityComparer<RiskItem>
        {
            public bool Equals(RiskItem x, RiskItem y) => x?.Id == y?.Id;
            public int GetHashCode(RiskItem obj) => obj.Id.GetHashCode();
        }
    }
}
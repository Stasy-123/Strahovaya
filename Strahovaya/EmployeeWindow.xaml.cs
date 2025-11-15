using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MigraDocCore.DocumentObjectModel;
using MigraDocCore.Rendering;
using Strahovaya.Models;

namespace Strahovaya
{
    public partial class EmployeeWindow : Window, INotifyPropertyChanged
    {
        private const string Cs =
            "Data Source=stud-mssql.sttec.yar.ru,38325;" +
            "Initial Catalog=user141_db;" +
            "User ID=user141_db;" +
            "Password=user141;" +
            "Encrypt=True;TrustServerCertificate=True;" +
            "MultipleActiveResultSets=True";

        public List<StatusItem> ContractStatusesSource { get; private set; } = new List<StatusItem>();
        public List<StatusItem> ClaimStatusesSource { get; private set; } = new List<StatusItem>();

        private List<ClientItem> _clients = new List<ClientItem>();
        private List<ContractRow> _clientContracts = new List<ContractRow>();
        private List<ClaimRow> _clientClaims = new List<ClaimRow>();
        private List<TariffItem> _tariffs = new List<TariffItem>();

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string prop = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));

        // Чтобы дизайнер открывался без параметров
        private readonly AuthenticatedUser _user;
        public EmployeeWindow() : this(null) { }

        public EmployeeWindow(AuthenticatedUser user)
        {
            InitializeComponent();
            _user = user;

            WindowState = WindowState.Maximized;

            GridClients.SelectionChanged += GridClients_SelectionChanged;
            // Вкладка тарифов теперь карточками — GridTariffs больше не используется
            // GridTariffs.SelectionChanged += GridTariffs_SelectionChanged;

            DataContext = this;

            Loaded += async (s, e) =>
            {
                await LoadDictionariesAsync();
                await LoadClientsAsync();
                await LoadTariffsAsync();
            };
        }

        // DTO
        public class StatusItem { public int Id { get; set; } public string Name { get; set; } public override string ToString() => Name; }

        public class ClientItem
        {
            public int Id { get; set; }
            public string Familia { get; set; }
            public string Name { get; set; }
            public string Otchestvo { get; set; }
            public DateTime? DataRozhdenia { get; set; }
            public string Phone { get; set; }
            public string Inn { get; set; }
            public string Address { get; set; }
            public string Fio => string.Format("{0} {1} {2}", Familia, Name, Otchestvo).Trim();
        }

        public class ContractRow
        {
            public int Id { get; set; }
            public string Product { get; set; }
            public string Period { get; set; }
            public int StatusId { get; set; }
            public string StatusName { get; set; }
            public decimal Premiya { get; set; }
            public DateTime DataNachala { get; set; }
            public DateTime DataOkonchaniya { get; set; }
        }

        public class ClaimRow
        {
            public int Id { get; set; }
            public DateTime DateEvent { get; set; }
            public int ContractId { get; set; }

            public string Risk { get; set; }
            public int StatusId { get; set; }
            public string StatusName { get; set; }
            public decimal SummaZayavlennaya { get; set; }
            public decimal SummaVyplachennaya { get; set; }
        }

        public class TariffItem
        {
            public int Id { get; set; }
            public string Product { get; set; }
            public string Period { get; set; }
            public decimal BazovayaStavka { get; set; }
            public DateTime DataNachala { get; set; }
            public DateTime DataOkonchaniya { get; set; }
            public string Image { get; set; }
            public List<string> Coeffs { get; set; } = new List<string>();

            public string Opisanie { get; set; }
        }


        public class ProductStatItem
        {
            public int ProductId { get; set; }
            public string Product { get; set; }
            public int ContractsCount { get; set; }
        }

        public List<ProductStatItem> ProductStats { get; private set; } = new List<ProductStatItem>();
        public int ProductStatsMax { get; private set; } = 0;
        // Справочники статусов
        private async Task LoadDictionariesAsync()
        {
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    cmd.CommandText = "SELECT id, name FROM kurs_status_dogovora ORDER BY id";
                    var contractStatuses = new List<StatusItem>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                            contractStatuses.Add(new StatusItem { Id = rd.GetInt32(0), Name = rd["name"].ToString() });
                    }
                    ContractStatusesSource = contractStatuses;
                    OnPropertyChanged(nameof(ContractStatusesSource));

                    cmd.CommandText = "SELECT id, name FROM kurs_status_uregulirovania ORDER BY id";
                    var claimStatuses = new List<StatusItem>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                            claimStatuses.Add(new StatusItem { Id = rd.GetInt32(0), Name = rd["name"].ToString() });
                    }
                    ClaimStatusesSource = claimStatuses;
                    OnPropertyChanged(nameof(ClaimStatusesSource));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки справочников: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Клиенты
        private async Task LoadClientsAsync(string search = null)
        {
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    if (string.IsNullOrWhiteSpace(search))
                    {
                        cmd.CommandText = @"
SELECT TOP 500 id, familia, name, otchestvo, data_rozhdenia, telefone, inn, adress
FROM kurs_klienty
ORDER BY familia, name";
                    }
                    else
                    {
                        cmd.CommandText = @"
SELECT TOP 500 id, familia, name, otchestvo, data_rozhdenia, telefone, inn, adress
FROM kurs_klienty
WHERE familia LIKE @q OR name LIKE @q OR otchestvo LIKE @q
   OR inn = @qExact OR telefone LIKE @q
ORDER BY familia, name";
                        cmd.Parameters.AddWithValue("@q", "%" + search + "%");
                        cmd.Parameters.AddWithValue("@qExact", search);
                    }

                    var list = new List<ClientItem>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            list.Add(new ClientItem
                            {
                                Id = rd.GetInt32(0),
                                Familia = rd["familia"] == DBNull.Value ? null : rd["familia"].ToString(),
                                Name = rd["name"] == DBNull.Value ? null : rd["name"].ToString(),
                                Otchestvo = rd["otchestvo"] == DBNull.Value ? null : rd["otchestvo"].ToString(),
                                DataRozhdenia = rd.IsDBNull(4) ? (DateTime?)null : rd.GetDateTime(4),
                                Phone = rd["telefone"] == DBNull.Value ? null : rd["telefone"].ToString(),
                                Inn = rd["inn"] == DBNull.Value ? null : rd["inn"].ToString(),
                                Address = rd["adress"] == DBNull.Value ? null : rd["adress"].ToString()
                            });
                        }
                    }

                    _clients = list;
                    GridClients.ItemsSource = _clients;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки клиентов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void GridClients_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (GridClients.SelectedItem is ClientItem c)
                await LoadClientDetailsAsync(c.Id);
            else
            {
                GridClientContracts.ItemsSource = null;
                GridClientClaims.ItemsSource = null;
            }
        }

        private async Task LoadClientDetailsAsync(int clientId)
        {
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    cmd.CommandText = @"
SELECT d.id,
       p.name AS product,
       d.data_nachala, d.data_okonchaniya,
       d.premiya,
       sd.id AS status_id, sd.name AS status_name
FROM kurs_dogovory d
LEFT JOIN kurs_tarif t ON t.id = d.tarif
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
LEFT JOIN kurs_status_dogovora sd ON sd.id = d.status
WHERE d.klient = @client
ORDER BY d.id DESC";
                    cmd.Parameters.AddWithValue("@client", clientId);

                    var contracts = new List<ContractRow>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var start = rd.GetDateTime(rd.GetOrdinal("data_nachala"));
                            var end = rd.GetDateTime(rd.GetOrdinal("data_okonchaniya"));
                            contracts.Add(new ContractRow
                            {
                                Id = rd.GetInt32(rd.GetOrdinal("id")),
                                Product = rd["product"] == DBNull.Value ? null : rd["product"].ToString(),
                                DataNachala = start,
                                DataOkonchaniya = end,
                                Period = string.Format("{0:dd.MM.yyyy} — {1:dd.MM.yyyy}", start, end),
                                Premiya = rd.IsDBNull(rd.GetOrdinal("premiya")) ? 0 : (decimal)rd["premiya"],
                                StatusId = rd.IsDBNull(rd.GetOrdinal("status_id")) ? 0 : rd.GetInt32(rd.GetOrdinal("status_id")),
                                StatusName = rd["status_name"] == DBNull.Value ? null : rd["status_name"].ToString()
                            });
                        }
                    }
                    _clientContracts = contracts;
                    GridClientContracts.ItemsSource = _clientContracts;

                    cmd.Parameters.Clear();
                    cmd.CommandText = @"
SELECT c.id,
       c.data_event,
       vr.name AS risk,
       su.id AS status_id, su.name AS status_name,
       ISNULL(c.summa_zayavlennaya,0) AS claimed,
       ISNULL(c.summa_vyplachennaya,0) AS paid
FROM kurs_strakhovye_sluchai c
JOIN kurs_dogovory d ON d.id = c.dogovor
LEFT JOIN kurs_vidy_riska vr ON vr.id = c.vid_riska
LEFT JOIN kurs_status_uregulirovania su ON su.id = c.status_uregulirovania
WHERE d.klient = @client
ORDER BY c.id DESC";
                    cmd.Parameters.AddWithValue("@client", clientId);

                    var claims = new List<ClaimRow>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            claims.Add(new ClaimRow
                            {
                                Id = rd.GetInt32(rd.GetOrdinal("id")),
                                DateEvent = rd.GetDateTime(rd.GetOrdinal("data_event")),
                                Risk = rd["risk"] == DBNull.Value ? null : rd["risk"].ToString(),
                                StatusId = rd.IsDBNull(rd.GetOrdinal("status_id")) ? 0 : rd.GetInt32(rd.GetOrdinal("status_id")),
                                StatusName = rd["status_name"] == DBNull.Value ? null : rd["status_name"].ToString(),
                                SummaZayavlennaya = (decimal)rd["claimed"],
                                SummaVyplachennaya = (decimal)rd["paid"]
                            });
                        }
                    }
                    _clientClaims = claims;
                    GridClientClaims.ItemsSource = _clientClaims;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки карточки клиента: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SearchClients_Click(object sender, RoutedEventArgs e)
        {
            await LoadClientsAsync(TbClientSearch.Text?.Trim());
        }

        private async void AddClient_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new AddClientDialog { Owner = this };
            if (dlg.ShowDialog() != true) return;

            var c = dlg.Result;

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_klienty
(familia, name, otchestvo, data_rozhdenia, telefone, inn, adress, snils, nomer_pasporta, seria_pasporta)
VALUES (@f, @n, @o, @b, @t, @inn, @a, @snils, @passnum, @passser);";

                    cmd.Parameters.AddWithValue("@f", (object)c.Familia ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@n", (object)c.Name ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@o", (object)c.Otchestvo ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@b", (object)c.Birth ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@t", (object)c.Phone ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@inn", (object)c.Inn ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@a", (object)c.Address ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@snils", (object)c.Snils ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@passnum", (object)c.PassNumber ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@passser", (object)c.PassSeries ?? DBNull.Value);

                    await cmd.ExecuteNonQueryAsync();
                }

                await LoadClientsAsync(TbClientSearch.Text?.Trim());
                MessageBox.Show("Клиент добавлен.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка добавления клиента: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task<List<TariffItem>> LoadTariffsLookupAsync(string search = null)
        {
            var list = new List<TariffItem>();
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    if (string.IsNullOrWhiteSpace(search))
                    {
                        cmd.CommandText = @"
SELECT t.id, p.name AS product, t.data_nachala, t.data_okonchaniya, t.bazovaya_stavka, t.image, t.opisanie
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
ORDER BY t.id DESC;";
                    }
                    else
                    {
                        cmd.CommandText = @"
SELECT t.id, p.name AS product, t.data_nachala, t.data_okonchaniya, t.bazovaya_stavka, t.image, t.opisanie
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
WHERE p.name LIKE @q
ORDER BY t.id DESC;";
                        cmd.Parameters.AddWithValue("@q", "%" + search + "%");
                    }

                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var start = rd.GetDateTime(rd.GetOrdinal("data_nachala"));
                            var end = rd.GetDateTime(rd.GetOrdinal("data_okonchaniya"));
                            var item = new TariffItem
                            {
                                Id = rd.GetInt32(0),
                                Product = rd["product"] == DBNull.Value ? null : rd["product"].ToString(),
                                DataNachala = start,
                                DataOkonchaniya = end,
                                Period = string.Format("{0:dd.MM.yyyy} — {1:dd.MM.yyyy}", start, end),
                                BazovayaStavka = rd.IsDBNull(rd.GetOrdinal("bazovaya_stavka")) ? 0 : (decimal)rd["bazovaya_stavka"],
                                Image = rd["image"] == DBNull.Value ? null : rd["image"].ToString(),
                                Opisanie = rd["opisanie"] == DBNull.Value ? null : rd["opisanie"].ToString() // ← НОВОЕ
                            };
                            list.Add(item);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки полного списка тарифов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return list;
        }


        private async void AddContractFromClient_Click(object sender, RoutedEventArgs e)
        {
            if (!(GridClients.SelectedItem is ClientItem client))
            {
                MessageBox.Show("Выберите клиента.");
                return;
            }

            // определим текущего сотрудника
            int insurerId = 0;
            try { insurerId = _user != null ? _user.Id : 0; } catch { insurerId = 0; }
            if (insurerId <= 0)
            {
                MessageBox.Show("Не удалось определить текущего сотрудника для поля «страховщик». Выполните вход заново.",
                                "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // грузим весь справочник тарифов для выпадающего списка
            var tariffsAll = await LoadTariffsLookupAsync(null);

            var dlg = new AddContractDialog(client, tariffsAll, Cs) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            var data = dlg.Result;

            var active = ContractStatusesSource.Find(s => string.Equals(s.Name, "Активен", StringComparison.OrdinalIgnoreCase));
            var statusId = active != null ? active.Id : (ContractStatusesSource.Count > 0 ? ContractStatusesSource[0].Id : 0);

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_dogovory
(data_zaklucheniya, data_nachala, data_okonchaniya, klient, tarif, object_strahovania, summa_strahovania, premiya, status, strakhovschik)
VALUES (@issue, @start, @end, @client, @tariff, @obj, @sumIns, @prem, @status, @insurer);
SELECT CAST(SCOPE_IDENTITY() AS int);";

                    cmd.Parameters.AddWithValue("@issue", data.Start);
                    cmd.Parameters.AddWithValue("@start", data.Start);
                    cmd.Parameters.AddWithValue("@end", data.End);
                    cmd.Parameters.AddWithValue("@client", data.ClientId);
                    cmd.Parameters.AddWithValue("@tariff", data.TariffId);
                    cmd.Parameters.AddWithValue("@obj", data.ObjectId);
                    cmd.Parameters.AddWithValue("@sumIns", data.SumIns);
                    cmd.Parameters.AddWithValue("@prem", data.Premium);
                    cmd.Parameters.AddWithValue("@status", statusId);
                    cmd.Parameters.AddWithValue("@insurer", insurerId); // ВАЖНО: текущий сотрудник

                    var id = (int)await cmd.ExecuteScalarAsync();
                    MessageBox.Show("Договор №" + id + " создан.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                await LoadProductStatsAsync();      // обновим диаграмму по продуктам, если выводите
                await LoadClientDetailsAsync(client.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка создания договора: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void AddClaimFromClient_Click(object sender, RoutedEventArgs e)
        {
            var client = GridClients.SelectedItem as ClientItem;
            if (client == null) { MessageBox.Show("Выберите клиента."); return; }

            var preselectedContractId = (GridClientContracts.SelectedItem as ContractRow)?.Id;

            var dlg = new AddClaimDialog(client, _clientContracts, preselectedContractId, Cs) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            var data = dlg.Result;

            var statusId = ClaimStatusesSource.Count > 0 ? ClaimStatusesSource[0].Id : 0;

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_strakhovye_sluchai
(data_event, vid_riska, status_uregulirovania, summa_zayavlennaya, summa_vyplachennaya, dogovor)
VALUES (@date, @risk, @status, @claimed, @paid, @dog);";

                    cmd.Parameters.AddWithValue("@date", data.DateEvent);
                    cmd.Parameters.AddWithValue("@risk", data.RiskId);
                    cmd.Parameters.AddWithValue("@status", statusId);
                    cmd.Parameters.AddWithValue("@claimed", data.Claimed);
                    cmd.Parameters.AddWithValue("@paid", data.Paid);
                    cmd.Parameters.AddWithValue("@dog", data.ContractId);

                    await cmd.ExecuteNonQueryAsync();
                }
                await LoadClientDetailsAsync(client.Id);
                MessageBox.Show("Страховой случай создан.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка создания случая: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SaveContractRow_Click(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement)?.DataContext as ContractRow;
            if (row == null) return;

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = "UPDATE kurs_dogovory SET status = @st WHERE id = @id;";
                    cmd.Parameters.AddWithValue("@st", row.StatusId);
                    cmd.Parameters.AddWithValue("@id", row.Id);
                    await cmd.ExecuteNonQueryAsync();
                }
                MessageBox.Show("Договор обновлён.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка сохранения договора: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportContractPdf_Click(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement)?.DataContext as ContractRow;
            if (row == null) return;

            // Получаем клиента, связанного с этим договором (пример — ты реализуешь свою логику)
            var client = GetClientByContractId(row.Id);
            if (client == null)
            {
                MessageBox.Show("Не удалось найти клиента для данного договора.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "PDF файл (*.pdf)|*.pdf",
                FileName = $"Договор_{row.Id}.pdf"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var doc = new Document();
                var sec = doc.AddSection();

                var normal = doc.Styles["Normal"];
                normal.Font.Name = "Segoe UI";
                normal.Font.Size = 11;

                // ===== Заголовок =====
                var title = sec.AddParagraph("ДОГОВОР СТРАХОВАНИЯ ТРАНСПОРТНОГО СРЕДСТВА");
                title.Format.Alignment = ParagraphAlignment.Center;
                title.Format.Font.Size = 16;
                title.Format.Font.Bold = true;
                sec.AddParagraph();

                // ===== Шапка =====
                sec.AddParagraph($"Номер договора: {row.Id}");
                sec.AddParagraph($"Дата заключения: {DateTime.Now:dd.MM.yyyy}");
                sec.AddParagraph();

                // ===== Стороны =====
                var p1 = sec.AddParagraph();
                p1.AddFormattedText("СТРАХОВАТЕЛЬ: ", TextFormat.Bold);
                p1.AddText($"{client.Fio}, дата рождения {client.DataRozhdenia:dd.MM.yyyy}, ИНН {client.Inn}, адрес: {client.Address}, телефон: {client.Phone}");
                p1.AddLineBreak();
                p1.AddFormattedText("СТРАХОВЩИК: ", TextFormat.Bold);
                p1.AddText("ООО «Надёжная страховая компания», лицензия ЦБ РФ № 123456 от 01.01.2020, адрес: г. Москва, ул. Примерная, д. 1.");
                p1.AddLineBreak();
                sec.AddParagraph();

                // ===== Предмет =====
                var subject = sec.AddParagraph();
                subject.AddFormattedText("1. Предмет договора", TextFormat.Bold);
                subject.AddLineBreak();
                subject.AddText("Настоящий договор определяет условия страхования транспортного средства по программам КАСКО и (или) ОСАГО. ");
                subject.AddText($"Страховщик принимает на себя обязательство при наступлении страхового случая возместить ущерб в порядке и на условиях, предусмотренных настоящим договором.");
                subject.AddLineBreak();
                subject.AddLineBreak();

                // ===== Условия =====
                var info = sec.AddParagraph();
                info.AddFormattedText("2. Условия страхования", TextFormat.Bold);
                info.AddLineBreak();
                info.AddText($"Продукт (тариф): {row.Product}");
                info.AddLineBreak();
                info.AddText($"Период страхования: {row.Period}");
                info.AddLineBreak();
                info.AddText($"Дата начала действия договора: {row.DataNachala:dd.MM.yyyy}");
                info.AddLineBreak();
                info.AddText($"Дата окончания действия договора: {row.DataOkonchaniya:dd.MM.yyyy}");
                info.AddLineBreak();
                info.AddText($"Страховая премия: {row.Premiya:N2} ₽");
                info.AddLineBreak();
                info.AddText($"Статус договора: {row.StatusName}");
                info.AddLineBreak();
                sec.AddParagraph();

                // ===== Права и обязанности =====
                var duties = sec.AddParagraph();
                duties.AddFormattedText("3. Права и обязанности сторон", TextFormat.Bold);
                duties.AddLineBreak();
                duties.AddText("3.1. Страхователь обязан своевременно уплачивать страховую премию, сохранять транспортное средство в исправном состоянии и немедленно извещать Страховщика о наступлении страхового случая.");
                duties.AddLineBreak();
                duties.AddText("3.2. Страховщик обязан произвести страховую выплату в сроки и на условиях, предусмотренных настоящим договором и правилами страхования.");
                duties.AddLineBreak();
                sec.AddParagraph();

                // ===== Завершающая часть =====
                var end = sec.AddParagraph();
                end.AddFormattedText("4. Срок действия договора", TextFormat.Bold);
                end.AddLineBreak();
                end.AddText("Настоящий договор вступает в силу с момента уплаты страховой премии и действует до истечения срока, указанного выше.");
                end.AddLineBreak();
                sec.AddParagraph();

                // ===== Подписи =====
                sec.AddParagraph("Подписи сторон:");
                sec.AddParagraph();
                sec.AddParagraph($"Страхователь: _____________________ / {client.Familia} /");
                sec.AddParagraph($"Страховщик: _____________________ / От имени ООО «Надёжная страховая компания» /");

                // ===== Сохранение PDF =====
                var renderer = new PdfDocumentRenderer(true) { Document = doc };
                renderer.RenderDocument();
                renderer.PdfDocument.Save(dlg.FileName);

                MessageBox.Show("PDF договора сформирован.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка экспорта PDF: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SaveClaimRow_Click(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement)?.DataContext as ClaimRow;
            if (row == null) return;

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
UPDATE kurs_strakhovye_sluchai
SET status_uregulirovania = @st,
    summa_zayavlennaya = @claimed,
    summa_vyplachennaya = @paid
WHERE id = @id;";
                    cmd.Parameters.AddWithValue("@st", row.StatusId);
                    cmd.Parameters.AddWithValue("@claimed", row.SummaZayavlennaya);
                    cmd.Parameters.AddWithValue("@paid", row.SummaVyplachennaya);
                    cmd.Parameters.AddWithValue("@id", row.Id);
                    await cmd.ExecuteNonQueryAsync();
                }
                MessageBox.Show("Случай обновлён.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка сохранения случая: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportClaimPdf_Click(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement)?.DataContext as ClaimRow;
            if (row == null) return;

            var dlg = new SaveFileDialog
            {
                Filter = "PDF файл (*.pdf)|*.pdf",
                FileName = $"Заявление_по_случаю_{row.Id}.pdf"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var doc = new Document();
                var sec = doc.AddSection();

                var normal = doc.Styles["Normal"];
                normal.Font.Name = "Segoe UI";
                normal.Font.Size = 11;

                // ===== Заголовок =====
                var title = sec.AddParagraph("ЗАЯВЛЕНИЕ О СТРАХОВОМ СЛУЧАЕ");
                title.Format.Alignment = ParagraphAlignment.Center;
                title.Format.Font.Size = 16;
                title.Format.Font.Bold = true;
                sec.AddParagraph();

                // ===== Шапка =====
                sec.AddParagraph($"Номер заявления: {row.Id}");
                sec.AddParagraph($"Дата составления: {DateTime.Now:dd.MM.yyyy}");
                sec.AddParagraph();

                // ===== 1. Информация о страховом случае =====
                var p1 = sec.AddParagraph();
                p1.AddFormattedText("1. Информация о страховом случае", TextFormat.Bold);
                p1.AddLineBreak();
                p1.AddText($"Дата наступления страхового события: {row.DateEvent:dd.MM.yyyy}");
                p1.AddLineBreak();
                p1.AddText($"Вид риска (характер происшествия): {row.Risk}");
                p1.AddLineBreak();
                p1.AddText($"Текущий статус урегулирования: {row.StatusName}");
                p1.AddLineBreak();
                p1.AddText($"Заявленная сумма возмещения: {row.SummaZayavlennaya:N2} ₽");
                p1.AddLineBreak();
                p1.AddText($"Фактически выплаченная сумма: {row.SummaVyplachennaya:N2} ₽");
                p1.AddLineBreak();
                sec.AddParagraph();

                // ===== 2. Подробное описание события =====
                var p2 = sec.AddParagraph();
                p2.AddFormattedText("2. Описание происшествия", TextFormat.Bold);
                p2.AddLineBreak();
                p2.AddText("Прошу рассмотреть данное заявление в связи с наступлением страхового события. ");
                p2.AddText("В результате происшествия были причинены повреждения застрахованному транспортному средству. ");
                p2.AddText("Все документы, подтверждающие факт и обстоятельства происшествия, прилагаются.");
                p2.AddLineBreak();
                p2.AddLineBreak();

                // ===== 3. Сведения о договоре страхования =====
                var p3 = sec.AddParagraph();
                p3.AddFormattedText("3. Сведения о договоре страхования", TextFormat.Bold);
                p3.AddLineBreak();
                p3.AddText($"Номер договора: {row.ContractId}");
                p3.AddLineBreak();
                p3.AddText("Категория страхования: транспортное средство (полис КАСКО/ОСАГО).");
                p3.AddLineBreak();
                p3.AddText("Все условия договора выполнены надлежащим образом, страховая премия уплачена в полном объёме.");
                p3.AddLineBreak();
                p3.AddLineBreak();

                // ===== 4. Заявления и подтверждения =====
                var p4 = sec.AddParagraph();
                p4.AddFormattedText("4. Заявления и подтверждения страхователя", TextFormat.Bold);
                p4.AddLineBreak();
                p4.AddText("Подтверждаю достоверность представленных сведений и обязательство предоставить дополнительные документы по запросу Страховщика. ");
                p4.AddText("Также подтверждаю, что не подавал аналогичных заявлений в отношении данного события в другую страховую организацию.");
                p4.AddLineBreak();
                p4.AddLineBreak();

                // ===== 5. Контактные данные и подписи =====
                var p5 = sec.AddParagraph();
                p5.AddFormattedText("5. Контактные данные для связи", TextFormat.Bold);
                p5.AddLineBreak();
                p5.AddText("Телефон: ________________________");
                p5.AddLineBreak();
                p5.AddText("Электронная почта: ________________________");
                p5.AddLineBreak();
                p5.AddText("Дата и подпись заявителя: ________________________ / ___________ /");
                p5.AddLineBreak();
                p5.AddLineBreak();
                p5.AddText("Подпись представителя страховой компании: ________________________ / ___________ /");
                p5.AddLineBreak();
                sec.AddParagraph();

                // ===== Примечание =====
                var note = sec.AddParagraph();
                note.Format.Font.Italic = true;
                note.Format.Font.Size = 9;
                note.AddText("Примечание: заявление хранится в электронном виде в системе страховой компании. Для получения оригинала документа заявителю необходимо обратиться в офис страховщика.");
                note.AddLineBreak();

                // ===== Рендеринг и сохранение =====
                var renderer = new PdfDocumentRenderer(true) { Document = doc };
                renderer.RenderDocument();
                renderer.PdfDocument.Save(dlg.FileName);

                MessageBox.Show("Заявление о страховом случае сформировано.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка экспорта PDF: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private ClientItem GetClientByContractId(int contractId)
        {
            using (var conn = new SqlConnection(Cs))
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
SELECT TOP 1 c.id, c.familia, c.name, c.otchestvo, c.data_rozhdenia,
       c.telefone, c.inn, c.adress
FROM kurs_klienty c
JOIN kurs_dogovory d ON d.klient = c.id
WHERE d.id = @id";
                cmd.Parameters.AddWithValue("@id", contractId);

                using (var rd = cmd.ExecuteReader())
                {
                    if (rd.Read())
                    {
                        return new ClientItem
                        {
                            Id = rd.GetInt32(0),
                            Familia = rd["familia"].ToString(),
                            Name = rd["name"].ToString(),
                            Otchestvo = rd["otchestvo"].ToString(),
                            DataRozhdenia = rd.IsDBNull(4) ? (DateTime?)null : rd.GetDateTime(4),
                            Phone = rd["telefone"].ToString(),
                            Inn = rd["inn"].ToString(),
                            Address = rd["adress"].ToString()
                        };
                    }
                }
            }
            return null;
        }



        // Тарифы: пагинация и карточки
        private int _tariffPage = 1;
        private int _tariffPageSize = 2;
        private int _tariffTotal = 0;
        private int _tariffTotalPages = 1;

        private void UpdateTariffPagerUI()
        {
            if (TxtTariffPageInfo != null)
                TxtTariffPageInfo.Text = $"Стр. {_tariffPage} из {_tariffTotalPages} ({_tariffTotal})";
            if (BtnTariffPrev != null)
                BtnTariffPrev.IsEnabled = _tariffPage > 1;
            if (BtnTariffNext != null)
                BtnTariffNext.IsEnabled = _tariffPage < _tariffTotalPages;
        }


        private async void SearchTariffs_Click(object sender, RoutedEventArgs e)
        {
            _tariffPage = 1;
            await LoadTariffsAsync(TbTariffSearch.Text?.Trim());
        }

        private async void TariffPrev_Click(object sender, RoutedEventArgs e)
        {
            if (_tariffPage > 1)
            {
                _tariffPage--;
                await LoadTariffsAsync(TbTariffSearch.Text?.Trim());
            }
        }

        private async void TariffNext_Click(object sender, RoutedEventArgs e)
        {
            if (_tariffPage < _tariffTotalPages)
            {
                _tariffPage++;
                await LoadTariffsAsync(TbTariffSearch.Text?.Trim());
            }
        }

        private async Task LoadTariffsAsync(string search = null)
        {
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();

                    // COUNT
                    cmd.CommandText = @"
SELECT COUNT(*)
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
WHERE (@q IS NULL OR p.name LIKE @q);";
                    cmd.Parameters.Add("@q", SqlDbType.NVarChar, 200).Value =
                        string.IsNullOrWhiteSpace(search) ? (object)DBNull.Value : $"%{search}%";

                    _tariffTotal = (int)await cmd.ExecuteScalarAsync();
                    _tariffTotalPages = Math.Max(1, (int)Math.Ceiling(_tariffTotal / (double)_tariffPageSize));
                    if (_tariffPage > _tariffTotalPages) _tariffPage = _tariffTotalPages;

                    // страница
                    // страница
                    cmd.Parameters.Clear();
                    cmd.CommandText = @"
SELECT t.id,
       p.name AS product,
       t.data_nachala, t.data_okonchaniya,
       t.bazovaya_stavka,
       t.image,
       t.opisanie
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
WHERE (@q IS NULL OR p.name LIKE @q)
ORDER BY t.id DESC
OFFSET @offset ROWS FETCH NEXT @ps ROWS ONLY;";
                    cmd.Parameters.Add("@q", SqlDbType.NVarChar, 200).Value =
                        string.IsNullOrWhiteSpace(search) ? (object)DBNull.Value : $"%{search}%";
                    cmd.Parameters.Add("@offset", SqlDbType.Int).Value = (_tariffPage - 1) * _tariffPageSize;
                    cmd.Parameters.Add("@ps", SqlDbType.Int).Value = _tariffPageSize;

                    var list = new List<TariffItem>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var start = rd.GetDateTime(rd.GetOrdinal("data_nachala"));
                            var end = rd.GetDateTime(rd.GetOrdinal("data_okonchaniya"));
                            list.Add(new TariffItem
                            {
                                Id = rd.GetInt32(0),
                                Product = rd["product"] == DBNull.Value ? null : rd["product"].ToString(),
                                DataNachala = start,
                                DataOkonchaniya = end,
                                Period = string.Format("{0:dd.MM.yyyy} — {1:dd.MM.yyyy}", start, end),
                                BazovayaStavka = rd.IsDBNull(rd.GetOrdinal("bazovaya_stavka")) ? 0 : (decimal)rd["bazovaya_stavka"],
                                Image = rd["image"] == DBNull.Value ? null : rd["image"].ToString(),
                                Opisanie = rd["opisanie"] == DBNull.Value ? null : rd["opisanie"].ToString(), // ← НОВОЕ
                                Coeffs = new List<string>()
                            });
                        }
                    }

                    // коэффициенты для всех карточек страницы
                    if (list.Count > 0)
                    {
                        var ids = string.Join(",", list.ConvertAll(t => t.Id.ToString()));
                        cmd.Parameters.Clear();
                        cmd.CommandText = $@"
SELECT k.tarif, tk.name, k.koefficient
FROM kurs_tarifnyy_koefficient k
LEFT JOIN kurs_tip_koefficienta tk ON tk.id = k.tip
WHERE k.tarif IN ({ids})
ORDER BY k.tarif, tk.name;";
                        var map = new Dictionary<int, List<string>>();
                        using (var rd = await cmd.ExecuteReaderAsync())
                        {
                            while (await rd.ReadAsync())
                            {
                                int tarifId = rd.GetInt32(0);
                                string name = rd.IsDBNull(1) ? "Коэффициент" : rd.GetString(1);
                                decimal val = rd.GetDecimal(2);
                                if (!map.TryGetValue(tarifId, out var lst))
                                    map[tarifId] = lst = new List<string>();
                                lst.Add($"{name}: {val:N4}");
                            }
                        }
                        foreach (var t in list)
                        {
                            if (map.TryGetValue(t.Id, out var lst) && lst.Count > 0)
                                t.Coeffs = lst;
                            else
                                t.Coeffs = new List<string> { "Коэффициенты не заданы" };
                        }
                    }

                    _tariffs = list;
                    if (LbTariffs != null)
                        LbTariffs.ItemsSource = _tariffs;
                    await LoadProductStatsAsync();

                    UpdateTariffPagerUI();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки тарифов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadProductStatsAsync(SqlConnection existingConn = null)
        {
            bool own = false;
            SqlConnection conn = existingConn;
            try
            {
                if (conn == null)
                {
                    conn = new SqlConnection(Cs);
                    await conn.OpenAsync();
                    own = true;
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT p.id,
       ISNULL(p.name, N'Без названия') AS product,
       COUNT(d.id) AS cnt
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
LEFT JOIN kurs_dogovory d ON d.tarif = t.id
GROUP BY p.id, p.name
ORDER BY cnt DESC, product;";

                    var list = new List<ProductStatItem>();
                    int max = 0;

                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var it = new ProductStatItem
                            {
                                ProductId = rd.GetInt32(0),
                                Product = rd.IsDBNull(1) ? "Без названия" : rd.GetString(1),
                                ContractsCount = rd.GetInt32(2)
                            };
                            list.Add(it);
                            if (it.ContractsCount > max) max = it.ContractsCount;
                        }
                    }

                    ProductStats = list;
                    ProductStatsMax = Math.Max(1, max);
                    OnPropertyChanged(nameof(ProductStats));
                    OnPropertyChanged(nameof(ProductStatsMax));
                }
            }
            catch (Exception ex)
            {
                // Не падаем — просто пустая диаграмма
                ProductStats = new List<ProductStatItem>();
                ProductStatsMax = 1;
                OnPropertyChanged(nameof(ProductStats));
                OnPropertyChanged(nameof(ProductStatsMax));
                System.Diagnostics.Debug.WriteLine("Ошибка загрузки статистики продуктов: " + ex.Message);
            }
            finally
            {
                if (own && conn != null) conn.Dispose();
            }
        }


        // Старый GridTariffs больше не используется — метод удалён
        // private async void GridTariffs_SelectionChanged(...) { ... }

        private async Task LoadTariffCoeffsAsync(int tariffId)
        {
            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
SELECT k.koefficient, tk.name
FROM kurs_tarifnyy_koefficient k
LEFT JOIN kurs_tip_koefficienta tk ON tk.id = k.tip
WHERE k.tarif = @tariff
ORDER BY tk.name";
                    cmd.Parameters.AddWithValue("@tariff", tariffId);

                    var lines = new List<string>();
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        while (await rd.ReadAsync())
                        {
                            var val = (decimal)rd["koefficient"];
                            var name = rd["name"] == DBNull.Value ? null : rd["name"].ToString();
                            lines.Add(string.Format("{0}: {1:N4}", name, val));
                        }
                    }
                  
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки коэффициентов: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void AddContractFromTariff_Click(object sender, RoutedEventArgs e)
        {
            // тариф — с карточки (DataContext) или текущая выбранная карточка
            var t = (sender as FrameworkElement)?.DataContext as TariffItem
                    ?? (LbTariffs?.SelectedItem as TariffItem);
            if (t == null)
            {
                MessageBox.Show("Выберите тариф.");
                return;
            }

            // Открываем диалог БЕЗ заранее выбранного клиента (клиент выбирается в окне),
            // но с предустановленным тарифом t.Id
            var dlg = new AddContractDialog(
                client: null,
                tariffs: _tariffs,
                connectionString: Cs,
                preselectedTariffId: t.Id)    // тариф подставлен
            { Owner = this };

            if (dlg.ShowDialog() != true) return;

            var data = dlg.Result;

            // статус по умолчанию
            var active = ContractStatusesSource.Find(s => string.Equals(s.Name, "Активен", StringComparison.OrdinalIgnoreCase));
            var statusId = active != null ? active.Id : (ContractStatusesSource.Count > 0 ? ContractStatusesSource[0].Id : 0);

            // страховщик — текущий пользователь (замените _user.Id на реальное свойство)
            int? insurerId = null;
            try { insurerId = (int?)_user?.Id; } catch { insurerId = null; }

            try
            {
                using (var conn = new SqlConnection(Cs))
                using (var cmd = conn.CreateCommand())
                {
                    await conn.OpenAsync();
                    cmd.CommandText = @"
INSERT INTO kurs_dogovory
(data_zaklyucheniya, data_nachala, data_okonchaniya, klient, tarif, object_strahovania, summa_strahovania, premiya, status, strakhovschik)
VALUES (@issue, @start, @end, @client, @tariff, @obj, @sumIns, @prem, @status, @insurer);
SELECT CAST(SCOPE_IDENTITY() AS int);";

                    cmd.Parameters.AddWithValue("@issue", data.Start);
                    cmd.Parameters.AddWithValue("@start", data.Start);
                    cmd.Parameters.AddWithValue("@end", data.End);
                    cmd.Parameters.AddWithValue("@client", data.ClientId);
                    cmd.Parameters.AddWithValue("@tariff", data.TariffId);
                    cmd.Parameters.AddWithValue("@obj", data.ObjectId);
                    cmd.Parameters.AddWithValue("@sumIns", data.SumIns);
                    cmd.Parameters.AddWithValue("@prem", data.Premium);
                    cmd.Parameters.AddWithValue("@status", statusId);
                    cmd.Parameters.AddWithValue("@insurer", (object)insurerId ?? DBNull.Value);

                    var id = (int)await cmd.ExecuteScalarAsync();
                    MessageBox.Show("Договор №" + id + " создан.", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                // Если в списке слева выбран клиент — обновим его карточку
                if (GridClients.SelectedItem is ClientItem sel)
                    await LoadClientDetailsAsync(sel.Id);

                await LoadProductStatsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка создания договора из тарифа: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            var mw = new MainWindow();
            mw.Show();
            Application.Current.MainWindow = mw;
            Close();
        }

        private async void ResetTariffs_Click(object sender, RoutedEventArgs e)
        {
            TbTariffSearch.Text = string.Empty;
            _tariffPage = 1;
            await LoadTariffsAsync(null);
        }

        private static string FindNameById(List<StatusItem> list, int id)
        {
            if (list == null) return id.ToString();
            var f = list.Find(x => x.Id == id);
            return f != null ? f.Name : id.ToString();
        }

        // Простейший inputbox (используется точечно)
        private string Prompt(string title)
        {
            var win = new Window
            {
                Title = title,
                Width = 420,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                Owner = this,
                Background = System.Windows.Media.Brushes.White
            };
            var grid = new Grid { Margin = new Thickness(12) };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tb = new TextBox { Margin = new Thickness(0, 0, 0, 8), Height = 28 };
            Grid.SetRow(tb, 0);
            grid.Children.Add(tb);

            var panel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Отмена", Width = 80 };
            ok.Click += (s, e) => { win.DialogResult = true; win.Close(); };
            cancel.Click += (s, e) => { win.DialogResult = false; win.Close(); };
            panel.Children.Add(ok); panel.Children.Add(cancel);
            Grid.SetRow(panel, 1);
            grid.Children.Add(panel);

            win.Content = grid;
            return win.ShowDialog() == true ? tb.Text : null;
        }
    }
}
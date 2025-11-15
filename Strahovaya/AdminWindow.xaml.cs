using Microsoft.Win32;
using Strahovaya.Models;
using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Linq;
using System.Collections.Generic;

namespace Strahovaya
{
    public partial class AdminWindow : Window
    {
        private readonly AuthenticatedUser _user;
        private const string Cs =
        "Data Source=stud-mssql.sttec.yar.ru,38325;" +
        "Initial Catalog=user141_db;" +
        "User ID=user141_db;" +
        "Password=user141;" +
        "Encrypt=True;TrustServerCertificate=True;" +
        "MultipleActiveResultSets=True";


        private DataTable _empTable, _tariffTable, _rolesTable, _productsTable;

        // Палитра для диаграмм
        private readonly Brush[] _chartPalette = new Brush[]
        {
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4C78A8")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F58518")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E45756")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#72B7B2")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#54A24B")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EECA3B")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B279A2")),
        (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF9DA6")),
        };

        private class PieSlice
        {
            public string Label { get; set; }
            public int Value { get; set; }
            public Brush Brush { get; set; }
        }

        private class LegendItem
        {
            public Brush Brush { get; set; }
            public string Text { get; set; }
        }

        public AdminWindow(AuthenticatedUser user)
        {
            InitializeComponent();
            _user = user;
            Title = "Панель администратора — " + _user.FullName;
            LoadAllAsync();
        }

        private async void LoadAllAsync()
        {
            await LoadRolesAsync();
            await LoadEmployeesAsync();
            await LoadClientsAsync();
            await LoadContractsAsync();
            await LoadProductsAsync();
            await LoadTariffsAsync();
            await LoadEmployeePieAsync();
            await LoadTariffPieAsync();
        }

        // ====== Роли ======
        private async Task LoadRolesAsync()
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                var da = new SqlDataAdapter("SELECT id, name FROM kurs_roli", conn);
                _rolesTable = new DataTable();
                da.Fill(_rolesTable);
                ColRole.ItemsSource = _rolesTable.DefaultView;
            }
        }

        // ====== Сотрудники ======
        private async Task LoadEmployeesAsync(string filter = null)
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                string sql = @"SELECT s.id, s.familia, s.name, s.otchestvo, s.telefone, s.adress,
                                  s.login, s.password, s.rol, r.name AS role_name
                           FROM kurs_sotrudniki s
                           LEFT JOIN kurs_roli r ON s.rol = r.id";
                if (!string.IsNullOrWhiteSpace(filter))
                    sql += @" WHERE s.familia LIKE @f OR s.name LIKE @f OR s.otchestvo LIKE @f
                          OR s.login LIKE @f OR s.telefone LIKE @f OR r.name LIKE @f";

                var da = new SqlDataAdapter(sql, conn);
                if (!string.IsNullOrWhiteSpace(filter))
                    da.SelectCommand.Parameters.AddWithValue("@f", "%" + filter + "%");

                _empTable = new DataTable();
                da.Fill(_empTable);
                GridEmployees.ItemsSource = _empTable.DefaultView;
            }
        }

        private async void SearchEmployees_Click(object sender, RoutedEventArgs e) =>
            await LoadEmployeesAsync(TbEmpSearch.Text);

        private async void ResetEmployees_Click(object sender, RoutedEventArgs e)
        {
            TbEmpSearch.Text = "";
            await LoadEmployeesAsync();
        }

        private async void AddEmployee_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new AddEmployeeDialog(Cs) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                await LoadEmployeesAsync(TbEmpSearch.Text);
                await LoadEmployeePieAsync(); // если используете диаграмму по сотрудникам
                MessageBox.Show("Сотрудник добавлен", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private async void DeleteEmployee_Click(object sender, RoutedEventArgs e)
        {
            if (GridEmployees.SelectedItem is DataRowView drv)
            {
                int id = drv.Row.Field<int?>("id") ?? 0;
                if (id == 0) { drv.Delete(); return; }

                if (MessageBox.Show("Удалить сотрудника?", "Подтверждение",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                try
                {
                    using (var conn = new SqlConnection(Cs))
                    {
                        await conn.OpenAsync();
                        using (var cmd = new SqlCommand("DELETE FROM kurs_sotrudniki WHERE id=@id", conn))
                        {
                            cmd.Parameters.AddWithValue("@id", id);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                    drv.Delete();

                }
                catch {
                    MessageBox.Show("Невозможно удалить сотрудника, так как есть связанные с ним договоры");
                }
            }
        }

        private async void SaveEmployees_Click(object sender, RoutedEventArgs e)
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                foreach (DataRow row in _empTable.Rows)
                {
                    if (row.RowState == DataRowState.Added)
                    {
                        using (var cmd = new SqlCommand(
                            @"INSERT INTO kurs_sotrudniki (familia,name,otchestvo,telefone,adress,login,password,rol)
                          VALUES(@f,@n,@o,@t,@a,@l,@p,@r)", conn))
                        {
                            cmd.Parameters.AddWithValue("@f", row["familia"] ?? "");
                            cmd.Parameters.AddWithValue("@n", row["name"] ?? "");
                            cmd.Parameters.AddWithValue("@o", row["otchestvo"] ?? "");
                            cmd.Parameters.AddWithValue("@t", row["telefone"] ?? "");
                            cmd.Parameters.AddWithValue("@a", row["adress"] ?? "");
                            cmd.Parameters.AddWithValue("@l", row["login"] ?? "");
                            cmd.Parameters.AddWithValue("@p", row["password"] ?? "");
                            cmd.Parameters.AddWithValue("@r", row["rol"] ?? 2);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                    else if (row.RowState == DataRowState.Modified)
                    {
                        using (var cmd = new SqlCommand(
                            @"UPDATE kurs_sotrudniki SET familia=@f,name=@n,otchestvo=@o,
                          telefone=@t,adress=@a,login=@l,password=@p,rol=@r WHERE id=@id", conn))
                        {
                            cmd.Parameters.AddWithValue("@id", row["id"]);
                            cmd.Parameters.AddWithValue("@f", row["familia"] ?? "");
                            cmd.Parameters.AddWithValue("@n", row["name"] ?? "");
                            cmd.Parameters.AddWithValue("@o", row["otchestvo"] ?? "");
                            cmd.Parameters.AddWithValue("@t", row["telefone"] ?? "");
                            cmd.Parameters.AddWithValue("@a", row["adress"] ?? "");
                            cmd.Parameters.AddWithValue("@l", row["login"] ?? "");
                            cmd.Parameters.AddWithValue("@p", row["password"] ?? "");
                            cmd.Parameters.AddWithValue("@r", row["rol"] ?? 2);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                }
            }
            await LoadEmployeesAsync(TbEmpSearch.Text);
            await LoadEmployeePieAsync(); // обновим диаграмму
            MessageBox.Show("Сотрудники сохранены");
        }

        // ===== Клиенты =====
        private async Task LoadClientsAsync()
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                var da = new SqlDataAdapter("SELECT id,familia,name,otchestvo,inn,telefone FROM kurs_klienty", conn);
                var dt = new DataTable();
                da.Fill(dt);
                dt.Columns["id"].ColumnName = "Номер";
                dt.Columns["familia"].ColumnName = "Фамилия";
                dt.Columns["name"].ColumnName = "Имя";
                dt.Columns["otchestvo"].ColumnName = "Отчество";
                dt.Columns["inn"].ColumnName = "ИНН";
                dt.Columns["telefone"].ColumnName = "Телефон";
                GridClients.ItemsSource = dt.DefaultView;
            }
        }

        // ===== Договоры =====
        private async Task LoadContractsAsync()
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                string sql = @"SELECT d.id,d.data_zaklucheniya,d.data_nachala,d.data_okonchaniya,
                           c.familia+' '+c.name AS Клиент,
                           s.familia+' '+s.name AS Сотрудник,
                           st.name AS Статус
                           FROM kurs_dogovory d
                           LEFT JOIN kurs_klienty c ON d.klient=c.id
                           LEFT JOIN kurs_sotrudniki s ON d.strakhovschik=s.id
                           LEFT JOIN kurs_status_dogovora st ON d.status=st.id";
                var da = new SqlDataAdapter(sql, conn);
                var dt = new DataTable();
                da.Fill(dt);
                dt.Columns["id"].ColumnName = "Номер";
                dt.Columns["data_zaklucheniya"].ColumnName = "Дата заключения";
                dt.Columns["data_nachala"].ColumnName = "Дата начала";
                dt.Columns["data_okonchaniya"].ColumnName = "Дата окончания";
                GridContracts.ItemsSource = dt.DefaultView;
            }

            // после загрузки договоров обновим диаграммы
            await LoadEmployeePieAsync();
            await LoadTariffPieAsync();
        }

        // ===== Продукты =====
        private async Task LoadProductsAsync()
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                var da = new SqlDataAdapter("SELECT id, name FROM kurs_strakhovye_produkty", conn);
                _productsTable = new DataTable();
                da.Fill(_productsTable);
                ColProduct.ItemsSource = _productsTable.DefaultView;
            }
        }

        // ===== Тарифы =====
        private async Task LoadTariffsAsync()
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                var da = new SqlDataAdapter("SELECT id,product,data_nachala,data_okonchaniya,bazovaya_stavka,image FROM kurs_tarif", conn);
                _tariffTable = new DataTable();
                da.Fill(_tariffTable);

                if (_tariffTable.Columns.Contains("data_nachala"))
                    _tariffTable.Columns["data_nachala"].DefaultValue = DateTime.Today;
                if (_tariffTable.Columns.Contains("data_okonchaniya"))
                    _tariffTable.Columns["data_okonchaniya"].DefaultValue = DateTime.Today.AddYears(1);

                GridTariffs.ItemsSource = _tariffTable.DefaultView;
            }
        }

        private async void AddTariff_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new AddTariffDialog(Cs) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                await LoadTariffsAsync();
                await LoadTariffPieAsync();
                MessageBox.Show("Тариф добавлен", "OK", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private async void DeleteTariff_Click(object sender, RoutedEventArgs e)
        {
            if (GridTariffs.SelectedItem is DataRowView drv)
            {
                int id = drv.Row.Field<int?>("id") ?? 0;
                if (id == 0) { drv.Delete(); return; }

                if (MessageBox.Show("Удалить тариф?", "Подтверждение",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                try
                {
                    using (var conn = new SqlConnection(Cs))
                    {
                        await conn.OpenAsync();
                        using (var cmd = new SqlCommand("DELETE FROM kurs_tarif WHERE id=@id", conn))
                        {
                            cmd.Parameters.AddWithValue("@id", id);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                    drv.Delete();

                }
                catch (Exception ex) {
                    MessageBox.Show("Невозможно удалить тариф, так как есть связанные с ним договоры или коэффициенты" + ex.Message);
                }
             
            }
        }

        private async void SaveTariffs_Click(object sender, RoutedEventArgs e)
        {
            using (var conn = new SqlConnection(Cs))
            {
                await conn.OpenAsync();
                foreach (DataRow row in _tariffTable.Rows)
                {
                    var start = row.Field<DateTime?>("data_nachala") ?? DateTime.Today;
                    var end = row.Field<DateTime?>("data_okonchaniya") ?? start.AddYears(1);
                    var prod = row["product"];
                    var rate = row["bazovaya_stavka"];
                    var img = row["image"] ?? "";

                    if (row.RowState == DataRowState.Added)
                    {
                        using (var cmd = new SqlCommand(
                            @"INSERT INTO kurs_tarif (product,data_nachala,data_okonchaniya,bazovaya_stavka,image)
                          VALUES(@p,@n,@k,@b,@i)", conn))
                        {
                            cmd.Parameters.AddWithValue("@p", prod);
                            cmd.Parameters.AddWithValue("@n", start);
                            cmd.Parameters.AddWithValue("@k", end);
                            cmd.Parameters.AddWithValue("@b", rate);
                            cmd.Parameters.AddWithValue("@i", img);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                    else if (row.RowState == DataRowState.Modified)
                    {
                        using (var cmd = new SqlCommand(
                            @"UPDATE kurs_tarif SET product=@p,data_nachala=@n,
                          data_okonchaniya=@k,bazovaya_stavka=@b,image=@i WHERE id=@id", conn))
                        {
                            cmd.Parameters.AddWithValue("@id", row["id"]);
                            cmd.Parameters.AddWithValue("@p", prod);
                            cmd.Parameters.AddWithValue("@n", start);
                            cmd.Parameters.AddWithValue("@k", end);
                            cmd.Parameters.AddWithValue("@b", rate);
                            cmd.Parameters.AddWithValue("@i", img);
                            await cmd.ExecuteNonQueryAsync();
                        }
                    }
                }
            }
            await LoadTariffsAsync();
            await LoadTariffPieAsync(); // обновим диаграмму по тарифам
            MessageBox.Show("Тарифы сохранены");
        }

        // ===== Диаграммы =====

        private System.Windows.Shapes.Path CreateSectorPath(double cx, double cy, double radius, double startAngle, double sweepAngle, Brush fill)
        {
            double startRad = Math.PI * startAngle / 180.0;
            double endRad = Math.PI * (startAngle + sweepAngle) / 180.0;

            Point p1 = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
            Point p2 = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

            var fig = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
            fig.Segments.Add(new LineSegment(p1, true));
            fig.Segments.Add(new ArcSegment(p2, new Size(radius, radius), 0, sweepAngle > 180, SweepDirection.Clockwise, true));
            fig.Segments.Add(new LineSegment(new Point(cx, cy), true));

            var geom = new PathGeometry();
            geom.Figures.Add(fig);

            return new System.Windows.Shapes.Path { Data = geom, Fill = fill, Stroke = Brushes.White, StrokeThickness = 1 };
        }

        private void DrawPie(Canvas canvas, List<PieSlice> data)
        {
            if (canvas == null) return;
            canvas.Children.Clear();
            if (data == null || data.Count == 0) return;

            double width = !double.IsNaN(canvas.Width) && canvas.Width > 0 ? canvas.Width : 360;
            double height = !double.IsNaN(canvas.Height) && canvas.Height > 0 ? canvas.Height : 220;

            double cx = width / 2.0;
            double cy = height / 2.0;
            double radius = Math.Min(width, height) / 2.0 - 4;

            double total = data.Sum(s => (double)s.Value);
            if (total <= 0) return;

            double start = -90; // сверху
            foreach (var s in data)
            {
                double sweep = s.Value / total * 360.0;
                if (sweep <= 0) continue;

                var sector = CreateSectorPath(cx, cy, radius, start, sweep, s.Brush);
                sector.ToolTip = string.Format("{0}: {1} ({2:0}%)", s.Label, s.Value, s.Value * 100.0 / total);
                canvas.Children.Add(sector);

                // подпись
                double mid = start + sweep / 2.0;
                double rad = mid * Math.PI / 180.0;
                var lbl = new TextBlock
                {
                    Text = s.Value.ToString(),
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 11
                };
                Canvas.SetLeft(lbl, cx + (radius * 0.6) * Math.Cos(rad) - 10);
                Canvas.SetTop(lbl, cy + (radius * 0.6) * Math.Sin(rad) - 8);
                canvas.Children.Add(lbl);

                start += sweep;
            }
        }

        // Диаграмма по сотрудникам
        private async Task LoadEmployeePieAsync(SqlConnection existingConn = null)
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

                var slices = new List<PieSlice>();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT s.id,
RTRIM(ISNULL(s.familia,'')) + ' ' + RTRIM(ISNULL(s.name,'')) AS fio,
COUNT(d.id) AS cnt
FROM kurs_sotrudniki s
LEFT JOIN kurs_dogovory d ON d.strakhovschik = s.id
GROUP BY s.id, s.familia, s.name
ORDER BY cnt DESC, fio;";
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        int color = 0;
                        while (await rd.ReadAsync())
                        {
                            int cnt = rd.GetInt32(2);
                            if (cnt <= 0) continue;
                            string fio = rd.IsDBNull(1) ? ("Сотрудник " + rd.GetInt32(0)) : rd.GetString(1);
                            slices.Add(new PieSlice { Label = fio, Value = cnt, Brush = _chartPalette[color % _chartPalette.Length] });
                            color++;
                        }
                    }
                }

    
            DrawPie(CvEmpPie, slices);

                var legend = new List<LegendItem>();
                int total = slices.Sum(s => s.Value);
                foreach (var s in slices)
                {
                    double p = total > 0 ? (double)s.Value / total * 100.0 : 0;
                    legend.Add(new LegendItem { Brush = s.Brush, Text = string.Format("{0} — {1} ({2:0}%)", s.Label, s.Value, p) });
                }
                IcEmpLegend.ItemsSource = legend;
            }
            catch (Exception ex)
            {
                CvEmpPie.Children.Clear();
                IcEmpLegend.ItemsSource = null;
                System.Diagnostics.Debug.WriteLine("Emp pie error: " + ex.Message);
            }
            finally
            {
                if (own && conn != null) conn.Dispose();
            }
        }

        // Диаграмма по тарифам
        private async Task LoadTariffPieAsync(SqlConnection existingConn = null)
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

                var slices = new List<PieSlice>();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT t.id,
ISNULL(p.name, N'Без названия') AS product,
COUNT(d.id) AS cnt
FROM kurs_tarif t
LEFT JOIN kurs_strakhovye_produkty p ON p.id = t.product
LEFT JOIN kurs_dogovory d ON d.tarif = t.id
GROUP BY t.id, p.name
ORDER BY cnt DESC, product;";
                    using (var rd = await cmd.ExecuteReaderAsync())
                    {
                        int color = 0;
                        while (await rd.ReadAsync())
                        {
                            int id = rd.GetInt32(0);
                            string prod = rd.IsDBNull(1) ? "Без названия" : rd.GetString(1);
                            int cnt = rd.GetInt32(2);
                            if (cnt <= 0) continue;
                            string label = string.Format("{0} (тариф №{1})", prod, id);
                            slices.Add(new PieSlice { Label = label, Value = cnt, Brush = _chartPalette[color % _chartPalette.Length] });
                            color++;
                        }
                    }
                }

    
            DrawPie(CvTariffPie, slices);

                var legend = new List<LegendItem>();
                int total = slices.Sum(s => s.Value);
                foreach (var s in slices)
                {
                    double p = total > 0 ? (double)s.Value / total * 100.0 : 0;
                    legend.Add(new LegendItem { Brush = s.Brush, Text = string.Format("{0} — {1} ({2:0}%)", s.Label, s.Value, p) });
                }
                IcTariffLegend.ItemsSource = legend;
            }
            catch (Exception ex)
            {
                CvTariffPie.Children.Clear();
                IcTariffLegend.ItemsSource = null;
                System.Diagnostics.Debug.WriteLine("Tariff pie error: " + ex.Message);
            }
            finally
            {
                if (own && conn != null) conn.Dispose();
            }
        }

        // ===== Работа с изображениями =====
        private void ImageCell_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is Border border && border.DataContext is DataRowView row)
            {
                var dlg = new OpenFileDialog
                {
                    Filter = "Изображения (*.png;*.jpg)|*.png;*.jpg",
                    Title = "Выбор изображения тарифа"
                };
                if (dlg.ShowDialog() == true)
                    CopyImageFile(dlg.FileName, row);
            }
        }

        private void ImageCell_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0 &&
                    sender is Border border && border.DataContext is DataRowView row)
                {
                    CopyImageFile(files[0], row);
                }
            }
        }

        private void CopyImageFile(string srcFile, DataRowView row)
        {
            string resourcesDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resourse");
            if (!Directory.Exists(resourcesDir))
                Directory.CreateDirectory(resourcesDir);

            string filename = System.IO.Path.GetFileName(srcFile);
            File.Copy(srcFile, System.IO.Path.Combine(resourcesDir, filename), true);
            row["image"] = filename;
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            var mw = new MainWindow();
            mw.Show();
            Application.Current.MainWindow = mw;
            Close();
        }
    }

    // ===== Конвертер пути картинки =====
    public class ImagePathConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string file = value as string;
            if (string.IsNullOrEmpty(file)) return null;

            file = file.Replace('\\', '/');
            string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file);
            System.Diagnostics.Debug.WriteLine("Путь к изображению: " + path);

            if (File.Exists(path))
                return new BitmapImage(new Uri(path, UriKind.Absolute));

            System.Diagnostics.Debug.WriteLine("⚠ Файл не найден!");
            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => null;
    }
}
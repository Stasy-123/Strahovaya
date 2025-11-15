using Microsoft.Win32;
using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Strahovaya
{
    public partial class AddTariffDialog : Window
    {
        private readonly string _cs;

        private DataTable _products;
        private DataTable _coeffTypes;

        private readonly ObservableCollection<CoeffRow> _coeffs = new ObservableCollection<CoeffRow>();

        private string _selectedImageAbsolute; // полный путь к выбранному файлу
        private string _selectedImageRelative; // относительный путь (для БД), например "Resources\\file.jpg"

        public AddTariffDialog(string connectionString)
        {
            InitializeComponent();
            _cs = connectionString;

            DpStart.SelectedDate = DateTime.Today;
            DpEnd.SelectedDate = DateTime.Today.AddYears(1);

            GridCoeffs.ItemsSource = _coeffs;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadProductsAsync();
            await LoadCoeffTypesAsync();

            // Привязываем список типов коэффициентов к колонке комбобокса
            if (_coeffTypes != null)
                ColCoeffType.ItemsSource = _coeffTypes.DefaultView;
        }

        private async Task LoadProductsAsync()
        {
            try
            {
                using (var conn = new SqlConnection(_cs))
                {
                    await conn.OpenAsync();
                    var da = new SqlDataAdapter("SELECT id, name FROM kurs_strakhovye_produkty", conn);
                    _products = new DataTable();
                    da.Fill(_products);
                    CbProduct.ItemsSource = _products.DefaultView;

                    if (_products.Rows.Count > 0)
                        CbProduct.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить список продуктов:\n" + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadCoeffTypesAsync()
        {
            try
            {
                using (var conn = new SqlConnection(_cs))
                {
                    await conn.OpenAsync();
                    var da = new SqlDataAdapter("SELECT id, name FROM kurs_tip_koefficienta ORDER BY name", conn);
                    _coeffTypes = new DataTable();
                    da.Fill(_coeffTypes);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить типы коэффициентов:\n" + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ===== Валидации ввода =====
        private void Rate_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^[0-9\.,]$");
        }

        private void Rate_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text)) { e.CancelCommand(); return; }
            string t = (string)e.DataObject.GetData(DataFormats.Text);
            if (!Regex.IsMatch(t, @"^\d+([\,\.]\d+)?$")) e.CancelCommand();
        }

        private void Coeff_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^[0-9\.,]$");
        }

        private void Coeff_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text)) { e.CancelCommand(); return; }
            string t = (string)e.DataObject.GetData(DataFormats.Text);
            if (!Regex.IsMatch(t, @"^\d+([\,\.]\d+)?$")) e.CancelCommand();
        }

        private void DpStart_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DpStart.SelectedDate.HasValue)
            {
                DpEnd.DisplayDateStart = DpStart.SelectedDate.Value;
                if (DpEnd.SelectedDate.HasValue && DpEnd.SelectedDate.Value < DpStart.SelectedDate.Value)
                    DpEnd.SelectedDate = DpStart.SelectedDate.Value;
            }
        }

        // ===== Выбор картинки =====
        private void SelectImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Изображения (*.png;*.jpg)|*.png;*.jpg",
                Title = "Выбор изображения тарифа"
            };
            if (dlg.ShowDialog() == true)
            {
                SetImage(dlg.FileName);
            }
        }

        private void Preview_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0)
                {
                    SetImage(files[0]);
                }
            }
        }

        private void SetImage(string path)
        {
            try
            {
                _selectedImageAbsolute = path;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                ImgPreview.Source = bmp;

                TbImageFile.Text = System.IO.Path.GetFileName(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить изображение:\n" + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                ImgPreview.Source = null;
                _selectedImageAbsolute = null;
                TbImageFile.Text = "";
            }
        }

        private string CopyImageToResources(string srcFile)
        {
            if (string.IsNullOrWhiteSpace(srcFile) || !File.Exists(srcFile))
                return null;

            string resourcesDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resourse");
            if (!Directory.Exists(resourcesDir))
                Directory.CreateDirectory(resourcesDir);

            string fileName = System.IO.Path.GetFileName(srcFile);
            string destPath = System.IO.Path.Combine(resourcesDir, fileName);

            File.Copy(srcFile, destPath, true);

            // В БД храним "Resources\\fileName"
            return System.IO.Path.Combine("Resourse", fileName);
        }

        // ===== Коэффициенты: добавить/удалить =====
        private void AddCoeff_Click(object sender, RoutedEventArgs e)
        {
            var row = new CoeffRow();

            // если знаем типы — подставим первый ещё не использованный (для удобства)
            if (_coeffTypes != null && _coeffTypes.Rows.Count > 0)
            {
                var used = _coeffs.Where(c => c.TipId.HasValue).Select(c => c.TipId.Value).ToHashSet();
                var first = _coeffTypes.AsEnumerable().Select(r => r.Field<int>("id")).FirstOrDefault(id => !used.Contains(id));
                if (first != 0) row.TipId = first;
                else row.TipId = _coeffTypes.AsEnumerable().Select(r => r.Field<int>("id")).First(); // всё занято: берём первый
            }

            _coeffs.Add(row);
            GridCoeffs.SelectedItem = row;
            GridCoeffs.ScrollIntoView(row);
        }

        private void RemoveCoeff_Click(object sender, RoutedEventArgs e)
        {
            if (GridCoeffs.SelectedItem is CoeffRow row)
                _coeffs.Remove(row);
        }

        // ===== Сохранение =====
        private async void Ok_Click(object sender, RoutedEventArgs e)
        {
            // Валидация основных полей
            if (CbProduct.SelectedValue == null)
            {
                MessageBox.Show("Выберите продукт.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!DpStart.SelectedDate.HasValue)
            {
                MessageBox.Show("Укажите дату начала.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!DpEnd.SelectedDate.HasValue)
            {
                MessageBox.Show("Укажите дату окончания.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (DpEnd.SelectedDate.Value < DpStart.SelectedDate.Value)
            {
                MessageBox.Show("Дата окончания не может быть раньше даты начала.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string rateText = (TbRate.Text ?? "").Trim().Replace(',', '.');
            if (!decimal.TryParse(rateText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal rate))
            {
                MessageBox.Show("Введите корректную базовую ставку (число).", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            rate = Math.Round(rate, 4, MidpointRounding.AwayFromZero);

            string opisanie = string.IsNullOrWhiteSpace(TbDescription.Text) ? null : TbDescription.Text.Trim();
            if (opisanie != null && opisanie.Length > 500) // MaxLength уже стоит, но на всякий
                opisanie = opisanie.Substring(0, 500);

            // Валидация коэффициентов
            // Разрешаем пустой список, но если строки есть — каждая обязана иметь tip и значение > 0
            var coeffErrors = ValidateCoeffs();
            if (coeffErrors != null)
            {
                MessageBox.Show(coeffErrors, "Проверьте коэффициенты", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Копируем изображение (если выбрано) в Resources и берём относительный путь
            _selectedImageRelative = CopyImageToResources(_selectedImageAbsolute);

            int productId = Convert.ToInt32(CbProduct.SelectedValue);
            DateTime start = DpStart.SelectedDate.Value.Date;
            DateTime end = DpEnd.SelectedDate.Value.Date;

            try
            {
                using (var conn = new SqlConnection(_cs))
                {
                    await conn.OpenAsync();
                    using (var tx = conn.BeginTransaction())
                    {
                        // 1) Вставка тарифа
                        int newTariffId;
                        using (var cmd = new SqlCommand(
                            @"INSERT INTO kurs_tarif (product, data_nachala, data_okonchaniya, bazovaya_stavka, image, opisanie)
                              VALUES(@p, @n, @k, @b, @i, @o);
                              SELECT CAST(SCOPE_IDENTITY() AS int);", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("@p", productId);
                            cmd.Parameters.AddWithValue("@n", start);
                            cmd.Parameters.AddWithValue("@k", end);

                            var pRate = new SqlParameter("@b", SqlDbType.Decimal) { Precision = 10, Scale = 4, Value = rate };
                            cmd.Parameters.Add(pRate);

                            cmd.Parameters.AddWithValue("@i", (object)_selectedImageRelative ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@o", (object)opisanie ?? DBNull.Value);

                            newTariffId = (int)await cmd.ExecuteScalarAsync();
                        }

                        // 2) Вставка коэффициентов (id НЕ identity — сгенерируем вручную)
                        if (_coeffs.Count > 0)
                        {
                            int nextId;
                            using (var cmdMax = new SqlCommand("SELECT ISNULL(MAX(id),0) FROM kurs_tarifnyy_koefficient WITH (UPDLOCK, HOLDLOCK)", conn, tx))
                            {
                                nextId = Convert.ToInt32(await cmdMax.ExecuteScalarAsync());
                            }

                            foreach (var c in _coeffs)
                            {
                                if (!c.TipId.HasValue || !c.Value.HasValue) continue;

                                nextId++;

                                using (var cmd = new SqlCommand(
                                    @"INSERT INTO kurs_tarifnyy_koefficient (id, tarif, tip, koefficient)
                                      VALUES(@id, @tarif, @tip, @k)", conn, tx))
                                {
                                    cmd.Parameters.AddWithValue("@id", nextId);
                                    cmd.Parameters.AddWithValue("@tarif", newTariffId);
                                    cmd.Parameters.AddWithValue("@tip", c.TipId.Value);

                                    var pk = new SqlParameter("@k", SqlDbType.Decimal) { Precision = 8, Scale = 3, Value = Math.Round(c.Value.Value, 3, MidpointRounding.AwayFromZero) };
                                    cmd.Parameters.Add(pk);

                                    await cmd.ExecuteNonQueryAsync();
                                }
                            }
                        }

                        tx.Commit();
                    }
                }

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка при добавлении тарифа:\n" + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string ValidateCoeffs()
        {
            if (_coeffs.Count == 0) return null;

            // нет дубликатов по типу
            var dups = _coeffs.Where(c => c.TipId.HasValue)
                              .GroupBy(c => c.TipId.Value)
                              .FirstOrDefault(g => g.Count() > 1);
            if (dups != null)
                return "Нельзя добавлять повторяющиеся типы коэффициентов.";

            foreach (var c in _coeffs)
            {
                if (!c.TipId.HasValue)
                    return "Выберите тип коэффициента в каждой строке.";
                if (!c.Value.HasValue)
                    return "Укажите значение коэффициента в каждой строке.";
                if (c.Value.Value <= 0)
                    return "Значение коэффициента должно быть больше 0.";
                // numeric(8,3) — ограничим разумно
                if (c.Value.Value > 99999m)
                    return "Значение коэффициента слишком велико.";
            }

            return null;
        }

        // ===== Внутренние модели =====
        public class CoeffRow
        {
            public int? TipId { get; set; }
            public decimal? Value { get; set; }
        }
    }
}
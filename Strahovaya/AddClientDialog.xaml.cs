using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Strahovaya
{
    public partial class AddClientDialog : Window
    {
        public class NewClientData
        {
            public string Familia { get; set; }
            public string Name { get; set; }
            public string Otchestvo { get; set; }
            public DateTime? Birth { get; set; }
            public string Phone { get; set; }      // формат: +7 (XXX) XXX-XX-XX
            public string Inn { get; set; }        // только цифры, 10/12
            public string Snils { get; set; }      // формат: XXX-XXX-XXX XX
            public string PassSeries { get; set; } // 4 цифры
            public string PassNumber { get; set; } // 6 цифр
            public string Address { get; set; }
        }

        public NewClientData Result { get; private set; }

        private static readonly Regex NameRegex = new Regex(@"^[А-ЯЁа-яё\-\s]+$", RegexOptions.Compiled);
        private static readonly SolidColorBrush ErrorBrush = new SolidColorBrush(Color.FromRgb(220, 53, 69));

        public AddClientDialog()
        {
            InitializeComponent();
            Result = new NewClientData();
        }

        // ===== Обработчики ввода/вставки =====

        // Имя/Фамилия/Отчество: только кириллица, пробел и дефис
        private void Name_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^[А-ЯЁа-яё\-\s]$");
        }

        private void Name_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text))
            {
                e.CancelCommand();
                return;
            }
            var text = (string)e.DataObject.GetData(DataFormats.Text);
            if (!NameRegex.IsMatch(text))
                e.CancelCommand();
        }

        // Только цифры
        private void Digits_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^\d$");
        }

        private void Digits_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text))
            {
                e.CancelCommand();
                return;
            }
            var text = (string)e.DataObject.GetData(DataFormats.Text);
            if (!Regex.IsMatch(text, @"^\d+$"))
                e.CancelCommand();
        }

        // Телефон: разрешаем цифры и базовые символы форматирования
        private void Phone_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^[0-9\+\(\)\-\s]$");
        }

        private void Phone_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text))
            {
                e.CancelCommand();
                return;
            }
            var text = (string)e.DataObject.GetData(DataFormats.Text);
            if (!Regex.IsMatch(text, @"^[0-9\+\(\)\-\s]+$"))
                e.CancelCommand();
        }

        // ===== Клик ОК: валидация и сбор результата =====
        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            ClearValidation();
            var errors = new List<string>();

            // Фамилия (обяз.)
            ValidateRequiredName(TbFamilia, "Фамилия", errors);

            // Имя (обяз.)
            ValidateRequiredName(TbName, "Имя", errors);

            // Отчество (необяз., но если задано — по правилам)
            ValidateOptionalName(TbOtch, "Отчество", errors);

            // Дата рождения (необяз., но если задана — не в будущем)
            if (DpBirth.SelectedDate.HasValue && DpBirth.SelectedDate.Value.Date > DateTime.Today)
            {
                MarkInvalid(DpBirth, "Дата рождения не может быть в будущем.");
                errors.Add("Дата рождения не может быть в будущем.");
            }

            // Телефон (необяз., но если задан — 11 цифр, начинается с 7 или 8; форматируем к +7)
            string phoneDigits = DigitsOnly(TbPhone.Text);
            string normalizedPhone = null;
            if (!string.IsNullOrWhiteSpace(TbPhone.Text))
            {
                if (phoneDigits.Length == 11 && (phoneDigits[0] == '7' || phoneDigits[0] == '8'))
                {
                    normalizedPhone = FormatPhone(phoneDigits);
                    TbPhone.Text = normalizedPhone;
                }
                else
                {
                    MarkInvalid(TbPhone, "Телефон должен содержать 11 цифр и начинаться с 7 или 8. Пример: +7 (999) 123-45-67");
                    errors.Add("Некорректный телефон.");
                }
            }

            // ИНН (необяз., но если задан — только цифры и длина 10 или 12)
            string innDigits = null;
            if (!string.IsNullOrWhiteSpace(TbInn.Text))
            {
                innDigits = DigitsOnly(TbInn.Text);
                if (!ValidateInn(innDigits))
                {
                    MarkInvalid(TbInn, "ИНН должен содержать 10 или 12 цифр.");
                    errors.Add("Некорректный ИНН.");
                }
                else
                {
                    TbInn.Text = innDigits;
                }
            }

            // СНИЛС (необяз., но если задан — только цифры и длина 11; форматируем XXX-XXX-XXX XX)
            string snilsDigits = null;
            string normalizedSnils = null;
            if (!string.IsNullOrWhiteSpace(TbSnils.Text))
            {
                snilsDigits = DigitsOnly(TbSnils.Text);
                if (!ValidateSnils(snilsDigits))
                {
                    MarkInvalid(TbSnils, "СНИЛС должен содержать 11 цифр.");
                    errors.Add("Некорректный СНИЛС.");
                }
                else
                {
                    normalizedSnils = FormatSnils(snilsDigits);
                    TbSnils.Text = normalizedSnils;
                }
            }

            // Паспорт (оба поля необяз., но если указано одно — требуем оба; серия 4 цифры, номер 6 цифр)
            string passSer = DigitsOnly(TbPassSer.Text);
            string passNum = DigitsOnly(TbPassNum.Text);
            bool hasAnyPassport = !string.IsNullOrWhiteSpace(TbPassSer.Text) || !string.IsNullOrWhiteSpace(TbPassNum.Text);

            if (hasAnyPassport)
            {
                if (passSer.Length != 4)
                {
                    MarkInvalid(TbPassSer, "Серия паспорта — 4 цифры.");
                    errors.Add("Некорректная серия паспорта (нужно 4 цифры).");
                }
                else
                {
                    TbPassSer.Text = passSer;
                }

                if (passNum.Length != 6)
                {
                    MarkInvalid(TbPassNum, "Номер паспорта — 6 цифр.");
                    errors.Add("Некорректный номер паспорта (нужно 6 цифр).");
                }
                else
                {
                    TbPassNum.Text = passNum;
                }
            }
            else
            {
                passSer = null;
                passNum = null;
            }

            // Если есть ошибки — показываем и не закрываем окно
            if (errors.Count > 0)
            {
                MessageBox.Show(string.Join("\n", errors), "Проверьте данные", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Собираем результат (нормализованные значения)
            Result.Familia = NormalizeName(TbFamilia.Text);
            Result.Name = NormalizeName(TbName.Text);
            Result.Otchestvo = string.IsNullOrWhiteSpace(TbOtch.Text) ? null : NormalizeName(TbOtch.Text);
            Result.Birth = DpBirth.SelectedDate;
            Result.Phone = normalizedPhone;               // формат: +7 (XXX) XXX-XX-XX или null
            Result.Inn = innDigits;                       // только цифры или null
            Result.Snils = normalizedSnils;               // форматированный или null
            Result.PassSeries = passSer;
            Result.PassNumber = passNum;
            Result.Address = string.IsNullOrWhiteSpace(TbAddr.Text) ? null : TbAddr.Text.Trim();

            DialogResult = true;
            Close();
        }

        // ===== Helpers =====

        private void ValidateRequiredName(TextBox tb, string field, List<string> errors)
        {
            var value = (tb.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                MarkInvalid(tb, $"{field} обязательно.");
                errors.Add($"{field} не заполнено.");
                return;
            }
            if (!NameRegex.IsMatch(value))
            {
                MarkInvalid(tb, $"{field}: допускаются только буквы (кириллица), пробел и дефис.");
                errors.Add($"{field} содержит недопустимые символы.");
                return;
            }
            tb.Text = NormalizeName(value);
        }

        private void ValidateOptionalName(TextBox tb, string field, List<string> errors)
        {
            var value = (tb.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!NameRegex.IsMatch(value))
            {
                MarkInvalid(tb, $"{field}: допускаются только буквы (кириллица), пробел и дефис.");
                errors.Add($"{field} содержит недопустимые символы.");
                return;
            }
            tb.Text = NormalizeName(value);
        }

        private static string NormalizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;
            // сжать повторные пробелы
            value = Regex.Replace(value.Trim(), @"\s{2,}", " ");
            return value;
        }

        private static string DigitsOnly(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());

        private static string FormatPhone(string digits11)
        {
            // нормализуем к +7
            if (digits11[0] == '8') digits11 = '7' + digits11.Substring(1);
            return $"+7 ({digits11.Substring(1, 3)}) {digits11.Substring(4, 3)}-{digits11.Substring(7, 2)}-{digits11.Substring(9, 2)}";
        }

        private static string FormatSnils(string d) => $"{d.Substring(0, 3)}-{d.Substring(3, 3)}-{d.Substring(6, 3)} {d.Substring(9, 2)}";

        private void MarkInvalid(Control c, string message)
        {
            c.BorderBrush = ErrorBrush;
            c.BorderThickness = new Thickness(1.5);
            c.ToolTip = message;
        }

        private void ClearValidation()
        {
            void Clear(Control c)
            {
                c.ClearValue(BorderBrushProperty);
                c.ClearValue(BorderThicknessProperty);
                c.ClearValue(ToolTipProperty);
            }

            Clear(TbFamilia);
            Clear(TbName);
            Clear(TbOtch);
            Clear(TbPhone);
            Clear(TbInn);
            Clear(TbSnils);
            Clear(TbPassSer);
            Clear(TbPassNum);
            Clear(TbAddr);

            DpBirth.ClearValue(BorderBrushProperty);
            DpBirth.ClearValue(BorderThicknessProperty);
            DpBirth.ClearValue(ToolTipProperty);
        }

        // ИНН: только цифры и длина 10 или 12
        private static bool ValidateInn(string inn)
        {
            return inn.Length == 10 || inn.Length == 12;
        }

        // СНИЛС: только цифры и длина 11
        private static bool ValidateSnils(string snils)
        {
            return snils.Length == 11;
        }
    }
}
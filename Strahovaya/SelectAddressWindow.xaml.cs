using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsPresentation;
using Newtonsoft.Json.Linq; // Добавим Newtonsoft.Json для парсинга JSON

namespace Strahovaya
{
    public partial class SelectAddressWindow : Window
    {
        private GMapMarker currentMarker;
        public string SelectedAddress { get; private set; }

        public SelectAddressWindow()
        {
            InitializeComponent();
            GMapControl.MapProvider = OpenStreetMapProvider.Instance;
            GMaps.Instance.Mode = AccessMode.ServerOnly;
            GMapControl.Position = new PointLatLng(55.751244, 37.618423);
            GMapControl.MinZoom = 5;
            GMapControl.MaxZoom = 17;
            GMapControl.Zoom = 11;
            GMapControl.ShowCenter = false;
        }

        private async void GMapControl_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var point = e.GetPosition(GMapControl);
            var latlng = GMapControl.FromLocalToLatLng((int)point.X, (int)point.Y);

            if (currentMarker != null)
                GMapControl.Markers.Remove(currentMarker);

            currentMarker = new GMapMarker(latlng)
            {
                Shape = new System.Windows.Shapes.Ellipse
                {
                    Width = 12,
                    Height = 12,
                    Stroke = Brushes.Red,
                    StrokeThickness = 2,
                    Fill = Brushes.OrangeRed,
                    ToolTip = "Выбранная точка"
                }
            };

            GMapControl.Markers.Add(currentMarker);

            TbSelected.Text = "Загрузка адреса...";
            SelectedAddress = null;
            BtnOk.IsEnabled = false;

            string addr = await ReverseGeocode(latlng.Lat, latlng.Lng);
            TbSelected.Text = addr;
            if (!string.IsNullOrWhiteSpace(addr))
            {
                SelectedAddress = addr;
                BtnOk.IsEnabled = true;
            }
        }

        private async Task<string> ReverseGeocode(double lat, double lon)
        {
            try
            {
                string url = $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat={lat.ToString(CultureInfo.InvariantCulture)}&lon={lon.ToString(CultureInfo.InvariantCulture)}&accept-language=ru";
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (WPFApp)");
                    var json = await http.GetStringAsync(url);
                    var data = JObject.Parse(json);
                    return data["display_name"]?.ToString() ?? $"Широта: {lat}, Долгота: {lon}";
                }
            }
            catch
            {
                return $"Широта: {lat}, Долгота: {lon}";
            }
        }


        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(SelectedAddress))
            {
                DialogResult = true;
                Close();
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

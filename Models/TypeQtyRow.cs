using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace PMC_Wholesale_POS.Models
{
    /// <summary>One price/qty line when adding an item to the cart.</summary>
    public class TypeQtyRow : INotifyPropertyChanged
    {
        public string ItemDisplayName { get; init; } = string.Empty;

        private double _price;
        private string _priceText = string.Empty;
        private double _quantity;
        private string _quantityText = string.Empty;

        public double Price
        {
            get => _price;
            set
            {
                var v = value < 0 ? 0 : Math.Round(value, 2);
                if (Math.Abs(_price - v) < 0.0001) return;
                _price = v;
                _priceText = v == 0 ? string.Empty : v.ToString("0.##", CultureInfo.CurrentCulture);
                OnPropertyChanged();
                OnPropertyChanged(nameof(PriceText));
                OnPropertyChanged(nameof(LineTotal));
                OnPropertyChanged(nameof(LineTotalDisplay));
            }
        }

        public string PriceText
        {
            get => _priceText;
            set
            {
                var raw = value ?? string.Empty;
                if (_priceText == raw) return;
                _priceText = raw;
                OnPropertyChanged();

                var trimmed = raw.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    _price = 0;
                    OnPropertyChanged(nameof(Price));
                    OnPropertyChanged(nameof(LineTotal));
                    OnPropertyChanged(nameof(LineTotalDisplay));
                    return;
                }

                if (TryParse(trimmed, out var n) && n >= 0)
                {
                    n = Math.Round(n, 2);
                    if (Math.Abs(_price - n) >= 0.0001)
                    {
                        _price = n;
                        OnPropertyChanged(nameof(Price));
                        OnPropertyChanged(nameof(LineTotal));
                        OnPropertyChanged(nameof(LineTotalDisplay));
                    }
                }
            }
        }

        public double Quantity
        {
            get => _quantity;
            set
            {
                var v = value < 0 ? 0 : Math.Round(value, 3);
                if (Math.Abs(_quantity - v) < 0.0001) return;
                _quantity = v;
                _quantityText = v == 0 ? string.Empty : v.ToString("0.###", CultureInfo.CurrentCulture);
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuantityText));
                OnPropertyChanged(nameof(LineTotal));
                OnPropertyChanged(nameof(LineTotalDisplay));
            }
        }

        public string QuantityText
        {
            get => _quantityText;
            set
            {
                var raw = value ?? string.Empty;
                if (_quantityText == raw) return;
                _quantityText = raw;
                OnPropertyChanged();

                var trimmed = raw.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    _quantity = 0;
                    OnPropertyChanged(nameof(Quantity));
                    OnPropertyChanged(nameof(LineTotal));
                    OnPropertyChanged(nameof(LineTotalDisplay));
                    return;
                }

                if (TryParse(trimmed, out var n) && n >= 0)
                {
                    n = Math.Round(n, 3);
                    if (Math.Abs(_quantity - n) >= 0.0001)
                    {
                        _quantity = n;
                        OnPropertyChanged(nameof(Quantity));
                        OnPropertyChanged(nameof(LineTotal));
                        OnPropertyChanged(nameof(LineTotalDisplay));
                    }
                }
            }
        }

        public double LineTotal => Math.Round(Price * Quantity, 2);
        public string LineTotalDisplay => $"Rs.{LineTotal:N0}";

        private static bool TryParse(string raw, out double n)
        {
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out n))
                return true;
            return double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

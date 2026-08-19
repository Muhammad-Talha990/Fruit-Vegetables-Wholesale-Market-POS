using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;
using PMC_Wholesale_POS.Services;

namespace PMC_Wholesale_POS.ViewModels
{
    /// <summary>
    /// ViewModel for the Dashboard screen.
    /// Shows today's summary statistics and recent bills.
    /// </summary>
    public class DashboardViewModel : BaseViewModel
    {
        public event Action<string>? EditBillRequested;

        private readonly ItemService _itemService;
        private readonly BillService _billService;
        private readonly AuthService _authService;
        private double _todaySales;
        public double TodaySales { get => _todaySales; set => SetProperty(ref _todaySales, value); }

        private int _todaySaleCount;
        public int TodaySaleCount { get => _todaySaleCount; set => SetProperty(ref _todaySaleCount, value); }

        private double _todayCredit;
        public double CustomerCredits { get => _todayCredit; set => SetProperty(ref _todayCredit, value); }

        private double _todayCashWasuli;
        public double TodayCashWasuli { get => _todayCashWasuli; set => SetProperty(ref _todayCashWasuli, value); }

        private double _todayOnlinePayments;
        public double TodayOnlinePayments { get => _todayOnlinePayments; set => SetProperty(ref _todayOnlinePayments, value); }

        private double _todayTotalReceived;
        public double TodayTotalReceived { get => _todayTotalReceived; set => SetProperty(ref _todayTotalReceived, value); }

        private int _totalProducts;
        public int TotalProducts { get => _totalProducts; set => SetProperty(ref _totalProducts, value); }

        private string _greeting = string.Empty;
        public string Greeting { get => _greeting; set => SetProperty(ref _greeting, value); }

        public ObservableCollection<TodayTransactionRow> RecentSales { get; set; } = new();
        private Bill? _selectedPreviewBill;
        public Bill? SelectedPreviewBill
        {
            get => _selectedPreviewBill;
            set => SetProperty(ref _selectedPreviewBill, value);
        }

        private bool _isBillPreviewOpen;
        public bool IsBillPreviewOpen
        {
            get => _isBillPreviewOpen;
            set => SetProperty(ref _isBillPreviewOpen, value);
        }

        public ICommand RefreshCommand { get; }
        public ICommand OpenBillDetailCommand { get; }
        public ICommand CloseBillPreviewCommand { get; }
        public ICommand EditBillCommand { get; }

        private readonly System.Windows.Threading.DispatcherTimer _clockTimer;
        private readonly CreditPaymentRepository _creditPaymentRepo;
        private DateTime _activeDashboardDate;
        public string CurrentTime => DateTime.Now.ToString("hh:mm:ss tt");
        public string TodayDateDisplay => DateTime.Now.ToString("dddd, dd MMMM yyyy");

        public DashboardViewModel(
            AuthService authService,
            ItemService itemService,
            BillService billService,
            CreditPaymentRepository creditPaymentRepo)
        {
            _authService  = authService;
            _itemService  = itemService;
            _billService  = billService;
            _creditPaymentRepo = creditPaymentRepo;

            var hour = DateTime.Now.Hour;
            var timeGreeting = hour < 12 ? "Good Morning" : hour < 17 ? "Good Afternoon" : "Good Evening";
            Greeting = $"{timeGreeting}, {authService.CurrentUser?.FullName ?? "User"}!";
            _activeDashboardDate = DateTime.Now.Date;

            RefreshCommand = new RelayCommand(LoadData);
            OpenBillDetailCommand = new RelayCommand<TodayTransactionRow>(OpenBillDetail);
            CloseBillPreviewCommand = new RelayCommand(_ => IsBillPreviewOpen = false);
            EditBillCommand = new RelayCommand<TodayTransactionRow>(EditBill, row => row?.CanEditBill == true);

            _clockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (s, e) =>
            {
                OnPropertyChanged(nameof(CurrentTime));
                RefreshForNewDayIfNeeded();
            };
            _clockTimer.Start();

            // Single hub — covers sales, credit payments, catalog-driven totals
            AppEvents.DataChanged += OnSalesChanged;
            LoadData();
        }

        private void OnSalesChanged()
        {
            AppEvents.InvokeOnUi(LoadData);
        }

        /// <summary>Called when Dashboard nav is opened — always refresh live totals.</summary>
        public void OnActivated() => LoadData();

        /// <summary>
        /// Same rule as the dashboard day rollover: when the calendar date changes
        /// (after midnight), today's list reloads and yesterday's bills lose Edit.
        /// Not 12:00 noon.
        /// </summary>
        private void RefreshForNewDayIfNeeded()
        {
            var currentDate = DateTime.Now.Date;
            if (currentDate == _activeDashboardDate)
                return;

            _activeDashboardDate = currentDate;
            OnPropertyChanged(nameof(TodayDateDisplay));
            LoadData();
        }

        private void LoadData()
        {
            try
            {
                RefreshGreeting();

                var from = DateTime.Today;
                var to = from.AddDays(1);
                var todayBills = _billService.GetTodayBills();
                var todayPayments = _creditPaymentRepo.GetByDateRange(from, to);

                TodaySales = Math.Round(todayBills.Sum(b => b.SubTotal), 2);
                TodaySaleCount = todayBills.Count;
                CustomerCredits = _billService.GetTodayTotalCredit();
                TotalProducts = _itemService.GetTotalItemCount();

                double cashReceived = 0;
                double onlineReceived = 0;

                foreach (var bill in todayBills)
                {
                    var amount = bill.AppliedReceived;
                    if (CreditService.IsOnlineMethod(bill.PaymentMethod))
                        onlineReceived += amount;
                    else
                        cashReceived += amount;
                }

                foreach (var pay in todayPayments)
                {
                    var amount = Math.Round(pay.Received, 2);
                    if (CreditService.IsOnlineMethod(pay.PaymentMethod))
                        onlineReceived += amount;
                    else
                        cashReceived += amount;
                }

                TodayCashWasuli = Math.Round(cashReceived, 2);
                TodayOnlinePayments = Math.Round(onlineReceived, 2);
                TodayTotalReceived = Math.Round(TodayCashWasuli + TodayOnlinePayments, 2);

                Dispatch(() =>
                {
                    var rows = new List<TodayTransactionRow>();
                    foreach (var bill in todayBills)
                        rows.Add(TodayTransactionRow.FromBill(bill));
                    foreach (var pay in todayPayments)
                        rows.Add(TodayTransactionRow.FromPayment(pay));

                    var editableIds = ComputeEditableBillIds(todayBills);
                    foreach (var row in rows)
                    {
                        if (row.Bill != null)
                            row.IsLatestCustomerBill = editableIds.Contains(row.Bill.BillId);
                    }

                    RecentSales.Clear();
                    foreach (var row in rows
                        .OrderByDescending(r => r.CreatedAt)
                        .ThenByDescending(r => r.InvoiceDisplay, StringComparer.OrdinalIgnoreCase))
                    {
                        RecentSales.Add(row);
                    }
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error("Dashboard failed to load data", ex);
            }
        }

        private void RefreshGreeting()
        {
            var hour = DateTime.Now.Hour;
            var timeGreeting = hour < 12 ? "Good Morning" : hour < 17 ? "Good Afternoon" : "Good Evening";
            Greeting = $"{timeGreeting}, {_authService.CurrentUser?.FullName ?? "User"}!";
        }

        private void OpenBillDetail(TodayTransactionRow? row)
        {
            if (row?.Bill == null) return;
            try
            {
                var freshBill = _billService.GetBillById(row.Bill.BillId);
                if (freshBill == null)
                    return;

                SelectedPreviewBill = freshBill;
                SelectedPreviewBill.ApplyReceiptMeta(_authService.CurrentUser?.FullName ?? "Cashier");
                IsBillPreviewOpen = true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to open bill detail", ex);
            }
        }

        private void EditBill(TodayTransactionRow? row)
        {
            if (row?.Bill == null || !row.CanEditBill) return;
            try
            {
                var freshBill = _billService.GetBillById(row.Bill.BillId);
                if (freshBill == null) return;
                if (!_billService.IsEditableToday(freshBill))
                    return;

                EditBillRequested?.Invoke(freshBill.BillId);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to open bill for edit", ex);
            }
        }

        public override void Dispose()
        {
            _clockTimer.Stop();
            base.Dispose();
        }

        private static HashSet<string> ComputeEditableBillIds(List<Bill> todayBills)
        {
            var editable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in todayBills
                .Where(b => !b.IsOpeningBalance && !string.IsNullOrWhiteSpace(CustomerGroupKey(b)))
                .GroupBy(CustomerGroupKey, StringComparer.OrdinalIgnoreCase))
            {
                var latestBill = group
                    .OrderByDescending(b => b.BillDateTime)
                    .ThenByDescending(b => b.BillId, StringComparer.OrdinalIgnoreCase)
                    .First();

                if (latestBill.BillDateTime.Date == DateTime.Today)
                    editable.Add(latestBill.BillId);
            }

            return editable;
        }

        private static string CustomerGroupKey(Bill bill)
        {
            if (!string.IsNullOrWhiteSpace(bill.CustomerId))
                return "id:" + bill.CustomerId.Trim();
            var name = bill.CustomerDisplayName?.Trim();
            return string.IsNullOrWhiteSpace(name) ? string.Empty : "name:" + name;
        }
    }

    public class TodayTransactionRow
    {
        public DateTime CreatedAt { get; set; }
        public string InvoiceDisplay { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string SubtotalDisplay { get; set; } = "—";
        public double PreviousCredit { get; set; }
        public double TotalBanam { get; set; }
        public double ReceivedAmount { get; set; }
        public double PendingCredit { get; set; }
        public bool HasPendingCredit => PendingCredit > 0.01;
        public bool IsPayment { get; set; }
        public string Status { get; set; } = "Paid";
        public bool IsCredit => string.Equals(Status, "Credit", StringComparison.OrdinalIgnoreCase);
        public string StatusLabel => IsCredit ? "Credit" : "Paid";
        public bool CanViewBill => Bill != null;
        public bool IsLatestCustomerBill { get; set; }
        public bool CanEditBill =>
            Bill != null
            && !IsPayment
            && !Bill.IsOpeningBalance
            && CreatedAt.Date == DateTime.Today
            && IsLatestCustomerBill;
        public string EditButtonToolTip =>
            CanEditBill
                ? "Edit this bill"
                : IsPayment
                    ? "Payments cannot be edited. Edit the customer's latest bill."
                    : "Only this customer's latest bill can be edited";
        public string StatusBackground => IsCredit ? "#FFF7ED" : "#ECFDF5";
        public string StatusBorderBrush => IsCredit ? "#FDBA74" : "#86EFAC";
        public string StatusForeground => IsCredit ? "#C2410C" : "#166534";
        public Bill? Bill { get; set; }
        public CreditPayment? Payment { get; set; }

        public static TodayTransactionRow FromBill(Bill bill)
        {
            var liveStatus = bill.Customer?.Status;
            return new TodayTransactionRow
            {
                CreatedAt = bill.BillDateTime,
                InvoiceDisplay = bill.InvoiceNumber,
                CustomerName = bill.CustomerDisplayName,
                SubtotalDisplay = $"Rs. {bill.SubTotal:N0}",
                PreviousCredit = Math.Round(bill.PreviousBalance, 2),
                TotalBanam = Math.Round(bill.TotalAmount > 0.01 ? bill.TotalAmount : bill.CombinedBanam, 2),
                ReceivedAmount = Math.Round(bill.AppliedReceived, 2),
                PendingCredit = Math.Round(bill.Credit, 2),
                IsPayment = false,
                Status = string.IsNullOrWhiteSpace(liveStatus)
                    ? Customer.StatusFromCredit(bill.Credit)
                    : liveStatus,
                Bill = bill
            };
        }

        public static TodayTransactionRow FromPayment(CreditPayment pay)
        {
            return new TodayTransactionRow
            {
                CreatedAt = pay.PaidAt,
                InvoiceDisplay = pay.PaymentId,
                CustomerName = string.IsNullOrWhiteSpace(pay.CustomerName) ? "—" : pay.CustomerName,
                SubtotalDisplay = "—",
                PreviousCredit = Math.Round(pay.PreviousBalance, 2),
                TotalBanam = Math.Round(pay.PreviousBalance, 2),
                ReceivedAmount = Math.Round(pay.Received, 2),
                PendingCredit = Math.Round(pay.Credit, 2),
                IsPayment = true,
                Status = string.IsNullOrWhiteSpace(pay.CustomerStatus)
                    ? Customer.StatusFromCredit(pay.Credit)
                    : pay.CustomerStatus,
                Payment = pay
            };
        }
    }
}

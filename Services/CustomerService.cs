using System;
using System.Collections.Generic;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public class CustomerService
    {
        private readonly CustomerRepository _customerRepo;

        public CustomerService(CustomerRepository customerRepo, BillRepository billRepo)
        {
            _customerRepo = customerRepo;
        }

        public void RegisterCustomer(Customer customer)
        {
            if (string.IsNullOrWhiteSpace(customer.Name))
                throw new ArgumentException("Customer name is required.");

            _customerRepo.Save(customer);
            AppLogger.Info($"Registered customer '{customer.Name}' ({customer.CustomerId}).");
        }

        public void UpdateCustomer(Customer customer)
        {
            if (string.IsNullOrWhiteSpace(customer.CustomerId))
                throw new ArgumentException("Customer ID is required.");
            if (string.IsNullOrWhiteSpace(customer.Name))
                throw new ArgumentException("Customer name is required.");

            _customerRepo.Update(customer);
        }

        public bool DeactivateCustomer(string customerId) => _customerRepo.SoftDelete(customerId);
        public bool ReactivateCustomer(string customerId) => _customerRepo.Reactivate(customerId);
        public List<Customer> GetAllCustomers(bool includeInactive = false) => _customerRepo.GetAll(includeInactive);
        public Customer? GetCustomerByPhone(string phone) => _customerRepo.GetByPhone(phone?.Trim() ?? string.Empty);
        public Customer? GetCustomerById(string id) => _customerRepo.GetById(id);
        public List<Customer> SearchCustomers(string query) => string.IsNullOrWhiteSpace(query) ? new() : _customerRepo.Search(query);
        public double GetPendingCredit(string customerId) => _customerRepo.GetCurrentCredit(customerId);

        public Customer? GetOrCreateWalkIn(string phone)
        {
            var existing = GetCustomerByPhone(phone);
            if (existing != null) return existing;

            var walkIn = new Customer { Name = "Walk-in Customer", Phone1 = phone };
            RegisterCustomer(walkIn);
            return walkIn;
        }

        public (int BillCount, double TotalAmount) GetCustomerStats(string customerId) => (0, 0);
        public Bill? GetLatestBill(string customerId) => null;

        public string NormalizePhone(string phone)
        {
            if (string.IsNullOrEmpty(phone)) return string.Empty;
            var result = new System.Text.StringBuilder();
            foreach (char c in phone)
                if (char.IsDigit(c)) result.Append(c);
            return result.ToString();
        }
    }
}

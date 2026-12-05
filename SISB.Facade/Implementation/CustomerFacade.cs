using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class CustomerFacade : ICustomerFacade
    {
        private readonly ICustomerRepository _customerRepository;

        public CustomerFacade(ICustomerRepository customerRepository)
        {
            _customerRepository = customerRepository;
        }

        // GET ALL CUSTOMERS
        public async Task<List<Customer>> GetCustomersAsync()
        {
            return await _customerRepository.GetAllAsync();
        }

        // GET CUSTOMER BY ID
        public async Task<Customer?> GetCustomerByIdAsync(int id)
        {
            if (id <= 0)
                return null;

            return await _customerRepository.GetByIdAsync(id);
        }

        // ADD CUSTOMER
        public async Task AddCustomerAsync(Customer customer)
        {
            ArgumentNullException.ThrowIfNull(customer);

            if (string.IsNullOrWhiteSpace(customer.Name))
                throw new ArgumentException("Customer name is required.");

            if (customer.CreditLimit < 0)
                throw new ArgumentException("Credit limit cannot be negative.");

            customer.Name = customer.Name.Trim();
            customer.Phone = customer.Phone?.Trim();
            customer.Email = customer.Email?.Trim();
            customer.Address = customer.Address?.Trim();

            customer.DueBalance = 0m;
            customer.IsActive = true;

            await _customerRepository.AddAsync(customer);
        }

        // UPDATE CUSTOMER INFORMATION
        public async Task<bool> UpdateCustomerAsync(Customer customer)
        {
            ArgumentNullException.ThrowIfNull(customer);

            if (customer.CustomerId <= 0)
                return false;

            if (string.IsNullOrWhiteSpace(customer.Name))
                return false;

            if (customer.CreditLimit < 0)
                return false;

            var existingCustomer =
                await _customerRepository.GetByIdAsync(customer.CustomerId);

            if (existingCustomer == null)
                return false;

            existingCustomer.Name = customer.Name.Trim();
            existingCustomer.Phone = customer.Phone?.Trim();
            existingCustomer.Email = customer.Email?.Trim();
            existingCustomer.Address = customer.Address?.Trim();
            existingCustomer.CreditLimit = customer.CreditLimit;

            await _customerRepository.UpdateAsync(existingCustomer);

            return true;
        }

        // ACTIVATE / DEACTIVATE CUSTOMER
        public async Task<bool> SetCustomerActiveAsync(int id, bool isActive)
        {
            if (id <= 0)
                return false;

            return await _customerRepository.SetActiveAsync(id, isActive);
        }

        // DELETE CUSTOMER
        public async Task<bool> DeleteCustomerAsync(int id)
        {
            if (id <= 0)
                return false;

            var customer = await _customerRepository.GetByIdAsync(id);

            if (customer == null)
                return false;

            return await _customerRepository.SetActiveAsync(id, false);
        }
    }
}
using System;

namespace PMC_Wholesale_POS.Exceptions
{
    /// <summary>
    /// Custom exception for business rule violations in the POS system.
    /// </summary>
    public class BusinessException : Exception
    {
        public BusinessException(string message) : base(message)
        {
        }

        public BusinessException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}

using System.Collections.Generic;

namespace GCTL.Core.ViewModels.PaymentReceiveEntry
{
    public class PaymentValidationResult
    {
        public bool IsValid => Errors.Count == 0;
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();

        public void AddError(string error)
        {
            if (!string.IsNullOrWhiteSpace(error) && !Errors.Contains(error))
            {
                Errors.Add(error);
            }
        }

        public void AddWarning(string warning)
        {
            if (!string.IsNullOrWhiteSpace(warning) && !Warnings.Contains(warning))
            {
                Warnings.Add(warning);
            }
        }
    }
}

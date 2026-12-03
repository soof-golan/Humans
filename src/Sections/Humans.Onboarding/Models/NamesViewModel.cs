using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Humans.Onboarding.Models;

internal sealed class NamesViewModel
{
    [Required(ErrorMessage = "Validation_Required")]
    [StringLength(100, ErrorMessage = "Validation_MaxLength")]
    [Display(Name = "Onboarding_BurnerNameLabel")]
    public string BurnerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Validation_Required")]
    [StringLength(100, ErrorMessage = "Validation_MaxLength")]
    [Display(Name = "Onboarding_LegalFirstNameLabel")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Validation_Required")]
    [StringLength(100, ErrorMessage = "Validation_MaxLength")]
    [Display(Name = "Onboarding_LegalLastNameLabel")]
    public string LastName { get; set; } = string.Empty;

    /// <summary>False hides the legal name fields; a saved legal name is kept.</summary>
    [BindNever]
    public bool LegalNameRequired { get; set; } = true;
}

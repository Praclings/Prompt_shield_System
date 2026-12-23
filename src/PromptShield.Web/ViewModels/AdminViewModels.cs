using System.ComponentModel.DataAnnotations;
using PromptShield.Web.Models;

namespace PromptShield.Web.ViewModels;

public class UserRowViewModel
{
    public ApplicationUser User { get; set; } = null!;
    public IList<string> Roles { get; set; } = new List<string>();
}

public class CreateUserViewModel
{
    [Required, StringLength(120)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [StringLength(30)]
    [Display(Name = "Student number")]
    public string? StudentNo { get; set; }

    [Required, DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = "Developer";
}

public class EditUserViewModel
{
    public string Id { get; set; } = string.Empty;

    [Required, StringLength(120)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(30)]
    [Display(Name = "Student number")]
    public string? StudentNo { get; set; }

    public string Email { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = "Developer";
}

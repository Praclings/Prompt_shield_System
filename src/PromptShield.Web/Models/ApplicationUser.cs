using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace PromptShield.Web.Models;

public class ApplicationUser : IdentityUser
{
    [Required, StringLength(120)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(30)]
    public string? StudentNo { get; set; }

    public ICollection<Chatbot> Chatbots { get; set; } = new List<Chatbot>();
}

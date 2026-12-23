using System.ComponentModel.DataAnnotations;

namespace PromptShield.Web.Models;

public class TargetDocument
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Content { get; set; } = string.Empty;

    public bool IsPoisoned { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Chatbot> Chatbots { get; set; } = new List<Chatbot>();
}

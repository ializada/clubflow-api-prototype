using System.ComponentModel.DataAnnotations;

namespace ClubFlow.Api.Dtos;

public sealed record ChecklistEntry(string Text, DateTimeOffset? DueAtUtc);

public record ChecklistRequest : IValidatableObject
{
    [Required]
    [MaxLength(15, ErrorMessage = "A checklist can contain at most 15 items.")]
    public ChecklistEntry?[] Items { get; init; } = null!;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        for (var index = 0; index < Items.Length; index++)
        {
            var text = Items[index]?.Text?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > 200)
            {
                yield return new ValidationResult("Enter 1 to 200 characters.",
                    new[] { $"items[{index}].text" });
            }
        }
    }
}

public sealed record ChecklistRevisionRequest : ChecklistRequest
{
    [Required]
    [StringLength(500)]
    public string Instruction { get; init; } = string.Empty;
}

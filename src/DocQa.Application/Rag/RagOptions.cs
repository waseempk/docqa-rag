using System.ComponentModel.DataAnnotations;

namespace DocQa.Application.Rag;

/// <summary>Retrieval and answer settings. Set under "Rag" in appsettings.json.</summary>
public class RagOptions
{
    public const string SectionName = "Rag";

    [Range(1, 20)] public int TopK { get; set; } = 4;
    /// <summary>For the chat screen. More than TopK, because people ask several things at once.</summary>
    [Range(1, 20)] public int ChatTopK { get; set; } = 8;
    [Range(0.0, 1.0)] public float MinScore { get; set; } = 0.25f;
    [Range(50, 4000)] public int MaxOutputTokens { get; set; } = 500;

    public void Validate() =>
        Validator.ValidateObject(this, new ValidationContext(this), validateAllProperties: true);
}

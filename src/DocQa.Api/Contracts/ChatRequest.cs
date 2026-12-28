using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

public record ChatRequest([Required, StringLength(1000)] string Message);

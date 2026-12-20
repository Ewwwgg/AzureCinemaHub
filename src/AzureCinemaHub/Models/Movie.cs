using System.ComponentModel.DataAnnotations;

namespace AzureCinemaHub.Models;

public sealed class Movie
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string BlobFileName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class MovieInput
{
    [Display(Name = "Назва"), Required(ErrorMessage = "Укажіть назву."), StringLength(120, ErrorMessage = "Максимум 120 символів.")]
    public string Title { get; set; } = "";
    [Display(Name = "Опис"), Required(ErrorMessage = "Додайте опис."), StringLength(1500, ErrorMessage = "Максимум 1500 символів.")]
    public string Description { get; set; } = "";
}

public sealed class MovieUpload : MovieInput
{
    [Display(Name = "Відео MP4"), Required(ErrorMessage = "Оберіть файл MP4.")]
    public IFormFile? Video { get; set; }
}

public sealed class MovieEdit : MovieInput
{
    public int Id { get; set; }
}

public sealed class LoginInput
{
    [Display(Name = "Пароль"), Required(ErrorMessage = "Уведіть пароль."), StringLength(256), DataType(DataType.Password)]
    public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

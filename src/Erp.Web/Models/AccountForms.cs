using System.ComponentModel.DataAnnotations;

namespace Erp.Web.Models;

public class LoginForm
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256)]
    public string Password { get; set; } = "";
}

public sealed class RegisterForm : LoginForm
{
    [Required, Compare(nameof(Password)), DataType(DataType.Password), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";
}

using Erp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Web.Controllers;

[Route("account")]
public sealed class AccountController(UserManager<IdentityUser> users, SignInManager<IdentityUser> sessions) : Controller
{
    [HttpGet("register")]
    public IActionResult Register() => User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Dashboard") : View();

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterForm form)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        if (!ModelState.IsValid) return View(form);

        var email = form.Email.Trim();
        var user = new IdentityUser { UserName = email, Email = email };
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, form.Password);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UserNameIndex" })
        {
            // Concurrent registrations can pass Identity validation before either commits.
            ModelState.AddModelError("", "Unable to register this email.");
            return View(form);
        }

        if (!result.Succeeded)
        {
            foreach (var message in result.Errors.Select(error =>
                error.Code.StartsWith("Duplicate", StringComparison.Ordinal)
                    ? "Unable to register this email." : error.Description).Distinct())
                ModelState.AddModelError("", message);
            return View(form);
        }

        await sessions.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginForm form, string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(form);

        var result = await sessions.PasswordSignInAsync(form.Email.Trim(), form.Password,
            isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded)
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Dashboard");

        ModelState.AddModelError("", "Unable to log in with these credentials.");
        return View(form);
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await sessions.SignOutAsync();
        return Redirect("~/");
    }
}

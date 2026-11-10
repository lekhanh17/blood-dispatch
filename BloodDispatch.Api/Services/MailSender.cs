using System.Net;
using System.Net.Mail;
using System.Text;

namespace BloodDispatch.Api.Services;

// =====================================================================
// GUI EMAIL - dung cho ma dat lai mat khau
//
// Cung kieu voi INotificationSender: hai cai dat, Program.cs chon luc
// khoi dong.
//   - SmtpMailSender    : gui that qua SMTP (vd. Gmail + App Password)
//   - ConsoleMailSender : chi ghi log, dung khi chua cau hinh SMTP
//
// Dat ten IMailSender chu khong phai IEmailSender de khoi trung voi
// IEmailSender<TUser> co san trong Microsoft.AspNetCore.Identity.
// =====================================================================

public interface IMailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}

/// <summary>
/// Gui qua SMTP. Cau hinh trong muc "Smtp" (Host, Port, User, Password,
/// FromName). Mat khau dat trong User Secrets, KHONG dat trong
/// appsettings.json vi file do nam trong repo.
/// </summary>
public sealed class SmtpMailSender : IMailSender
{
    private readonly IConfiguration _cfg;

    public SmtpMailSender(IConfiguration cfg) => _cfg = cfg;

    public async Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var host = _cfg["Smtp:Host"] ?? "smtp.gmail.com";
        var port = int.TryParse(_cfg["Smtp:Port"], out var p) ? p : 587;
        var user = _cfg["Smtp:User"]!;
        var password = _cfg["Smtp:Password"]!;
        var fromName = _cfg["Smtp:FromName"] ?? "BloodDispatch";

        using var message = new MailMessage
        {
            From = new MailAddress(user, fromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = htmlBody,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true
        };
        message.To.Add(to);

        using var smtp = new SmtpClient(host, port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(user, password)
        };

        await smtp.SendMailAsync(message, ct);
    }
}

/// <summary>
/// Ban du phong khi chua cau hinh SMTP: in noi dung email ra log.
/// Du de demo - nhin cua so console cua backend la thay ma.
/// </summary>
public sealed class ConsoleMailSender : IMailSender
{
    private readonly ILogger<ConsoleMailSender> _logger;

    public ConsoleMailSender(ILogger<ConsoleMailSender> logger) => _logger = logger;

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        _logger.LogWarning(
            "[EMAIL GIA LAP - chua cau hinh SMTP] Gui toi {To} | {Subject}\n{Body}",
            to, subject, htmlBody);
        return Task.CompletedTask;
    }
}
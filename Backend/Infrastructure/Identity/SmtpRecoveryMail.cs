using System.Net;
using System.Net.Mail;

namespace Caja;

internal sealed class SmtpRecoveryMail(IConfiguration config, ILogger<SmtpRecoveryMail> log) : IRecoveryMail
{
    public async Task SendAsync(RecoveryAddress address, string token)
    {
        try
        {
            var publicUrl = config["Smtp:PublicUrl"] ?? "http://localhost:4200";
            var link = publicUrl.TrimEnd('/') + "/reset-password?token=" + Uri.EscapeDataString(token);
            using var message = new MailMessage(
                config["Smtp:From"] ?? "cuentas@caja.test", address.Email,
                "Acceso a tu cuenta de Caja",
                $"Tu nombre de usuario es {address.Username}.\n\nAbre este enlace para definir tu contraseña. Caduca en 20 minutos y solo se utiliza una vez.\n\n{link}\n\nSi no solicitaste este cambio, puedes ignorar el mensaje.");
            using var smtp = new SmtpClient(config["Smtp:Host"] ?? "localhost", config.GetValue("Smtp:Port", 1025));
            smtp.EnableSsl = config.GetValue("Smtp:EnableSsl", false);
            if (!string.IsNullOrEmpty(config["Smtp:Username"]))
                smtp.Credentials = new NetworkCredential(config["Smtp:Username"], config["Smtp:Password"]);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await smtp.SendMailAsync(message, timeout.Token);
        }
        catch (Exception ex) when (ex is SmtpException or OperationCanceledException or InvalidOperationException or FormatException or ArgumentException)
        {
            log.LogError("Falló la entrega de recuperación para usuario {ActorId} ({ErrorKind})", address.Id, ex.GetType().Name);
        }
    }
}

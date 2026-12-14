using InfraPulse.Application.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InfraPulse.Infrastructure.Notifications;

/// <summary>
/// Abhi outbound email provider configure nahi hai. Development mein reset token log mein likha jaata hai taaki flow
/// test ho sake; baaki environments mein sirf itna log hota hai ki reset request aayi thi (token kabhi nahi).
/// Production mein citizens ke self-service reset ke liye isse ek real email sender (SMTP ya provider) se badalna hoga.
/// </summary>
public sealed partial class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger, IHostEnvironment env) : INotificationSender
{
    public Task SendPasswordResetAsync(string email, string resetToken, CancellationToken ct)
    {
        if (env.IsDevelopment())
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                var encoded = Uri.EscapeDataString(resetToken);
                LogResetDev(logger, email, encoded);
            }
        }
        else
            LogReset(logger);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "[DEV ONLY] Password reset for {Email}. Token (URL-encoded): {Token}")]
    private static partial void LogResetDev(ILogger logger, string email, string token);

    [LoggerMessage(Level = LogLevel.Information, Message = "Password reset requested; email delivery is not configured in v1.")]
    private static partial void LogReset(ILogger logger);
}

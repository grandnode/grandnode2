using Grand.Domain.Messages;

namespace Grand.Module.Installer.Services.MessageTemplates;

public static partial class MessageTemplateSeed
{
    /// <summary>
    ///     What is booked, when, and the order it was booked with
    /// </summary>
    private const string ReservationRows = @"<table role='presentation' style='width:100%; border-collapse: collapse; font-size: 14px; margin: 16px 0;'>
                <tr><td style='padding: 0.4em 0;'><strong>Product:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.ProductName}}</td></tr>
                <tr><td style='padding: 0.4em 0;'><strong>Date:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Date}}</td></tr>
                {% if Reservation.Resource != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Resource:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Resource}}</td></tr>
                {% endif %}
                {% if Reservation.Parameter != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Option:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Parameter}}</td></tr>
                {% endif %}
                {% if Reservation.Duration != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Duration:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Duration}}</td></tr>
                {% endif %}
                <tr><td style='padding: 0.4em 0;'><strong>Order number:</strong></td><td style='padding: 0.4em 0;'>{{Order.OrderNumber}}</td></tr>
                </table>";

    private static IEnumerable<MessageTemplate> ReservationTemplates(string ea)
    {
        return new List<MessageTemplate> {
            new() {
                Name = "ReservationReminder.CustomerNotification",
                Subject = "{{Store.Name}} — Reminder: your reservation on {{Reservation.Date}}",
                Body = Layout(
                    "A reminder: your reservation begins soon.",
                    "Your reservation begins soon",
                    @"<p>Hello {{Order.CustomerFullName}},</p>
                <p>This is a friendly reminder of your reservation of <strong>{{Reservation.ProductName}}</strong> on <strong>{{Reservation.Date}}</strong>.</p>"
                    + ReservationRows
                    + "{% if Reservation.Url != '' %}" + Button("{{Reservation.Url}}", "View your reservations") +
                    "{% endif %}"
                    + @"<p>If you have any questions, just reply to this email.</p>"),
                IsActive = true,
                EmailAccountId = ea
            }
        };
    }
}

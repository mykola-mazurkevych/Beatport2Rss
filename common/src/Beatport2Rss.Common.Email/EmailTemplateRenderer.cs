using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email;

public static class EmailTemplateRenderer
{
    public static EmailContent Render(EmailTemplate template, object model) =>
        new(template.Subject.Render(model).TrimEnd('\r', '\n'),
            template.Html.Render(model),
            template.Text.Render(model));
}
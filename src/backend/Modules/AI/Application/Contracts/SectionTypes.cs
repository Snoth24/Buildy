namespace Buildy.Modules.AI.Application.Contracts;

public static class SectionTypes
{
    public const string Hero = "hero";
    public const string About = "about";
    public const string Services = "services";
    public const string Gallery = "gallery";
    public const string Testimonials = "testimonials";
    public const string Contact = "contact";
    public const string Form = "form";
    public const string Cta = "cta";
    public const string Whatsapp = "whatsapp";
    public const string Text = "text";
    public const string Image = "image";
    public const string Footer = "footer";

    public static IReadOnlyCollection<string> All { get; } = Array.AsReadOnly(
    [
        Hero,
        About,
        Services,
        Gallery,
        Testimonials,
        Contact,
        Form,
        Cta,
        Whatsapp,
        Text,
        Image,
        Footer
    ]);
}

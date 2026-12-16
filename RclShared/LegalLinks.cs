namespace RclShared;

/// <summary>
///     Adressen der Rechtstexte. Die Texte selbst liegen nur in der Website (emineo-net.github.io,
///     <c>Components/Pages/Legal</c>); die Desktop-Apps verlinken dorthin.
/// </summary>
public static class LegalLinks
{
    private const string BaseUrl = "https://emineo-net.github.io/legal/";

    public const string Imprint = BaseUrl + "imprint";
    public const string Privacy = BaseUrl + "privacy";
    public const string Terms = BaseUrl + "terms";
    public const string Withdrawal = BaseUrl + "withdrawal";
}

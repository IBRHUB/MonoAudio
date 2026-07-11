using System.Text.RegularExpressions;

namespace MonoAudio.Core;

public static partial class AudioEndpointIdentity
{
    [GeneratedRegex(@"\{(?<id>[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\}\s*$")]
    private static partial Regex EndpointGuidPattern();

    public static Guid GetEndpointGuid(string endpointId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointId);
        Match match = EndpointGuidPattern().Match(endpointId);
        if (!match.Success || !Guid.TryParse(match.Groups["id"].Value, out Guid value))
            throw new FormatException("The audio endpoint ID does not end with a GUID.");
        return value;
    }
}

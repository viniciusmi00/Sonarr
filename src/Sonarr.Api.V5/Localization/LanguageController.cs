using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Localization;

[V5ApiController]
public class LanguageController : RestController<LanguageResource>
{
    protected override LanguageResource GetResourceById(int id)
    {
        var language = (Language)id;

        return new LanguageResource
        {
            Id = (int)language,
            Name = language.ToString(),
            Identifier = GetIdentifier(language)
        };
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<LanguageResource>> GetAll()
    {
        var languageResources = Language.All.Select(l => new LanguageResource
        {
            Id = (int)l,
            Name = l.ToString(),
            Identifier = GetIdentifier(l)
        })
                                .OrderBy(l => l.Id > 0).ThenBy(l => l.Name)
                                .ToList();

        return TypedResults.Ok(languageResources);
    }

    private static string? GetIdentifier(Language language)
    {
        if (language == Language.Unknown || language == Language.Original)
        {
            return null;
        }

        var isoLanguage = IsoLanguages.Get(language);

        if (isoLanguage == null)
        {
            return null;
        }

        var identifier = isoLanguage.TwoLetterCode;

        if (isoLanguage.CountryCode.IsNotNullOrWhiteSpace())
        {
            identifier = $"{identifier}-{isoLanguage.CountryCode.ToUpperInvariant()}";
        }

        return identifier;
    }
}

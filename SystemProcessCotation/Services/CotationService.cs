using HtmlAgilityPack;
using System.Globalization;
using System.Text;
using System.Text.Json;

public class CotationService : ICotationService
{
    private const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
    private const string PreferredLanguages = "pt-BR,pt;q=0.9,en-US;q=0.8,en;q=0.7";
    private const string AcceptedContentTypes = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
    private static readonly string[] HiddenClassNames =
    [
        "hidden",
        "d-none",
        "sr-only",
        "visually-hidden"
    ];
    private static readonly string[] PriceAttributeNames =
    [
        "data-price",
        "data-current-price",
        "data-last-price",
        "data-market-price",
        "data-quote",
        "data-value",
        "aria-label",
        "title",
        "content",
        "value"
    ];

    private readonly HttpClient _httpClient;

    public CotationService(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    public async Task<CotationResult> GetCotationAsync(string symbol, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedSymbol = StockSymbol.NormalizeOrThrow(symbol);

        try
        {
            var url = $"https://www.fundamentus.com.br/detalhes.php?papel={Uri.EscapeDataString(normalizedSymbol)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
            request.Headers.TryAddWithoutValidation("Accept-Language", PreferredLanguages);
            request.Headers.TryAddWithoutValidation("Accept", AcceptedContentTypes);

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var price = ExtractCotationPrice(doc);
            if (price > 0)
            {
                return new CotationResult
                {
                    Symbol = normalizedSymbol,
                    Price = price.Value,
                    Timestamp = DateTime.UtcNow
                };
            }

            throw new InvalidOperationException($"Não foi possível extrair a cotação para {normalizedSymbol}.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"Erro ao buscar cotação para {normalizedSymbol}: {ex.Message}", ex);
        }
    }

    private static double? ExtractCotationPrice(HtmlDocument doc)
    {
        foreach (var text in ExtractCotationCandidates(doc))
        {
            if (PriceParser.TryParse(text, out var price) && price > 0)
            {
                return price;
            }
        }

        return null;
    }

    private static IEnumerable<string> ExtractCotationCandidates(HtmlDocument doc)
    {
        foreach (var labeledPrice in ExtractValuesAfterCotationLabels(doc))
        {
            yield return labeledPrice;
        }

        foreach (var metadataPrice in ExtractMetadataPrices(doc))
        {
            yield return metadataPrice;
        }

        foreach (var jsonLdPrice in ExtractJsonLdPrices(doc))
        {
            yield return jsonLdPrice;
        }

        foreach (var attributePrice in ExtractSemanticDataAttributePrices(doc))
        {
            yield return attributePrice;
        }

        foreach (var testIdPrice in ExtractTestIdPrices(doc))
        {
            yield return testIdPrice;
        }

        var highlightedPriceCells = doc.DocumentNode.SelectNodes(
            "//td[contains(concat(' ', normalize-space(@class), ' '), ' data ') " +
            "and contains(concat(' ', normalize-space(@class), ' '), ' destaque ') " +
            "and contains(concat(' ', normalize-space(@class), ' '), ' w3 ')]");

        if (highlightedPriceCells is null)
        {
            yield break;
        }

        foreach (var cell in highlightedPriceCells)
        {
            if (IsHidden(cell))
            {
                continue;
            }

            foreach (var text in ExtractPriceTexts(cell))
            {
                yield return text;
            }
        }
    }

    private static IEnumerable<string> ExtractSemanticDataAttributePrices(HtmlDocument doc)
    {
        var priceNodes = doc.DocumentNode.SelectNodes("//*[@data-price or @data-price-value or @data-last-trade-price or @data-last-trade or @data-regular-market-price or @data-regular-market-previous-close or @data-regular-market-day-high or @data-regular-market-day-low or @data-fifty-two-week-high or @data-fifty-two-week-low or @data-post-market-price or @data-pre-market-price or @data-after-hours-price or @data-delayed-price or @data-current-price or @data-last-price or @data-market-price or @data-stock-price or @data-quote or @data-quote-price or @data-value or @data-bid or @data-ask or @data-close or @data-close-price or @data-settlement or @data-settlement-price or @data-nav-price or @data-indicative-price or @data-average-price or @data-vwap-price or @data-open or @data-open-price or @data-high or @data-low or @data-previous-close or @data-previous-close-price or @data-adjusted-close or @data-last or @data-current or @data-closing-price or @data-opening-price or @data-final-price]");
        if (priceNodes is null)
        {
            yield break;
        }

        foreach (var node in priceNodes)
        {
            if (!IsHidden(node))
            {
                yield return node.GetAttributeValue("data-price", string.Empty);
                yield return node.GetAttributeValue("data-price-value", string.Empty);
                yield return node.GetAttributeValue("data-last-trade-price", string.Empty);
                yield return node.GetAttributeValue("data-last-trade", string.Empty);
                yield return node.GetAttributeValue("data-regular-market-price", string.Empty);
                yield return node.GetAttributeValue("data-regular-market-previous-close", string.Empty);
                yield return node.GetAttributeValue("data-regular-market-day-high", string.Empty);
                yield return node.GetAttributeValue("data-regular-market-day-low", string.Empty);
                yield return node.GetAttributeValue("data-fifty-two-week-high", string.Empty);
                yield return node.GetAttributeValue("data-fifty-two-week-low", string.Empty);
                yield return node.GetAttributeValue("data-post-market-price", string.Empty);
                yield return node.GetAttributeValue("data-pre-market-price", string.Empty);
                yield return node.GetAttributeValue("data-after-hours-price", string.Empty);
                yield return node.GetAttributeValue("data-delayed-price", string.Empty);
                yield return node.GetAttributeValue("data-current-price", string.Empty);
                yield return node.GetAttributeValue("data-last-price", string.Empty);
                yield return node.GetAttributeValue("data-market-price", string.Empty);
                yield return node.GetAttributeValue("data-stock-price", string.Empty);
                yield return node.GetAttributeValue("data-quote", string.Empty);
                yield return node.GetAttributeValue("data-quote-price", string.Empty);
                yield return node.GetAttributeValue("data-value", string.Empty);
                yield return node.GetAttributeValue("data-bid", string.Empty);
                yield return node.GetAttributeValue("data-ask", string.Empty);
                yield return node.GetAttributeValue("data-close", string.Empty);
                yield return node.GetAttributeValue("data-close-price", string.Empty);
                yield return node.GetAttributeValue("data-settlement", string.Empty);
                yield return node.GetAttributeValue("data-settlement-price", string.Empty);
                yield return node.GetAttributeValue("data-nav-price", string.Empty);
                yield return node.GetAttributeValue("data-indicative-price", string.Empty);
                yield return node.GetAttributeValue("data-average-price", string.Empty);
                yield return node.GetAttributeValue("data-vwap-price", string.Empty);
                yield return node.GetAttributeValue("data-open", string.Empty);
                yield return node.GetAttributeValue("data-open-price", string.Empty);
                yield return node.GetAttributeValue("data-high", string.Empty);
                yield return node.GetAttributeValue("data-low", string.Empty);
                yield return node.GetAttributeValue("data-previous-close", string.Empty);
                yield return node.GetAttributeValue("data-previous-close-price", string.Empty);
                yield return node.GetAttributeValue("data-adjusted-close", string.Empty);
                yield return node.GetAttributeValue("data-last", string.Empty);
                yield return node.GetAttributeValue("data-current", string.Empty);
                yield return node.GetAttributeValue("data-closing-price", string.Empty);
                yield return node.GetAttributeValue("data-opening-price", string.Empty);
                yield return node.GetAttributeValue("data-final-price", string.Empty);
            }
        }
    }

    private static IEnumerable<string> ExtractTestIdPrices(HtmlDocument doc)
    {
        var priceNodes = doc.DocumentNode.SelectNodes("//*[@data-testid]");
        if (priceNodes is null)
        {
            yield break;
        }

        foreach (var node in priceNodes)
        {
            var testId = node.GetAttributeValue("data-testid", string.Empty);
            if (IsHidden(node)
                || (!testId.Contains("price", StringComparison.OrdinalIgnoreCase)
                    && !testId.Contains("quote", StringComparison.OrdinalIgnoreCase)
                    && !testId.Contains("preco", StringComparison.OrdinalIgnoreCase)
                    && !testId.Contains("cotacao", StringComparison.OrdinalIgnoreCase)
                    && !testId.Contains("valor", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            foreach (var text in ExtractPriceTexts(node))
            {
                yield return text;
            }
        }
    }

    private static IEnumerable<string> ExtractMetadataPrices(HtmlDocument doc)
    {
        var metadataNodes = doc.DocumentNode.SelectNodes("//meta[@content]");
        if (metadataNodes is null)
        {
            yield break;
        }

        foreach (var metadataNode in metadataNodes)
        {
            if (IsHidden(metadataNode) || !HasPriceMetadataName(metadataNode))
            {
                continue;
            }

            var content = metadataNode.GetAttributeValue("content", string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(content))
            {
                yield return content;
            }
        }
    }

    private static IEnumerable<string> ExtractJsonLdPrices(HtmlDocument doc)
    {
        var scriptNodes = doc.DocumentNode.SelectNodes("//script[@type]");
        if (scriptNodes is null)
        {
            yield break;
        }

        foreach (var scriptNode in scriptNodes)
        {
            if (IsHidden(scriptNode) || !IsJsonLdType(scriptNode.GetAttributeValue("type", string.Empty)))
            {
                continue;
            }

            foreach (var price in TryExtractJsonPrices(scriptNode.InnerText))
            {
                yield return price;
            }
        }
    }

    private static bool IsJsonLdType(string contentType) =>
        contentType.Contains("ld+json", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> TryExtractJsonPrices(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var prices = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(json);
            CollectJsonPrices(document.RootElement, prices);
        }
        catch (JsonException)
        {
            return [];
        }

        return prices;
    }

    private static void CollectJsonPrices(JsonElement element, ICollection<string> prices)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (IsJsonPriceProperty(property.Name))
                    {
                        CollectJsonPriceValues(property.Value, prices);
                    }

                    CollectJsonPrices(property.Value, prices);
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectJsonPrices(item, prices);
                }
                break;
        }
    }

    private static void CollectJsonPriceValues(JsonElement element, ICollection<string> prices)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var stringValue = element.GetString();
                if (!string.IsNullOrWhiteSpace(stringValue))
                {
                    prices.Add(stringValue);
                }
                break;

            case JsonValueKind.Number:
                prices.Add(element.GetRawText());
                break;

            case JsonValueKind.Object:
            case JsonValueKind.Array:
                CollectJsonPrices(element, prices);
                break;
        }
    }

    private static bool IsJsonPriceProperty(string name) =>
        name.Equals("price", StringComparison.OrdinalIgnoreCase)
        || name.Equals("currentPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastTradePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("tradePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastSalePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastSale", StringComparison.OrdinalIgnoreCase)
        || name.Equals("markPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("referencePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("benchmarkPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("auctionPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("indicativeMatchPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("theoreticalPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("closingAuctionPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastAuctionPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastTradePriceOnly", StringComparison.OrdinalIgnoreCase)
        || name.Equals("latestPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("iexRealtimePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("marketPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("regularMarketPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("regularMarketPreviousClose", StringComparison.OrdinalIgnoreCase)
        || name.Equals("previousClose", StringComparison.OrdinalIgnoreCase)
        || name.Equals("previousClosePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastClosePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lastClosingPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("adjustedClose", StringComparison.OrdinalIgnoreCase)
        || name.Equals("adjustedClosePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("closePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("closingPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("close", StringComparison.OrdinalIgnoreCase)
        || name.Equals("officialClose", StringComparison.OrdinalIgnoreCase)
        || name.Equals("bidPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("bid", StringComparison.OrdinalIgnoreCase)
        || name.Equals("askPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("ask", StringComparison.OrdinalIgnoreCase)
        || name.Equals("postMarketPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("afterHoursPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("extendedMarketPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("delayedPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("settlementPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("navPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("indicativePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("preMarketPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("averagePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("weightedAveragePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("volumeWeightedAveragePrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("midPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("openPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("open", StringComparison.OrdinalIgnoreCase)
        || name.Equals("regularMarketOpen", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lowPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("dayLow", StringComparison.OrdinalIgnoreCase)
        || name.Equals("regularMarketDayLow", StringComparison.OrdinalIgnoreCase)
        || name.Equals("fiftyTwoWeekLow", StringComparison.OrdinalIgnoreCase)
        || name.Equals("fiftyTwoWeekHigh", StringComparison.OrdinalIgnoreCase)
        || name.Equals("targetMeanPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("targetHighPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("targetLowPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("targetMedianPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("targetPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("fairValue", StringComparison.OrdinalIgnoreCase)
        || name.Equals("highPrice", StringComparison.OrdinalIgnoreCase)
        || name.Equals("high", StringComparison.OrdinalIgnoreCase)
        || name.Equals("dayHigh", StringComparison.OrdinalIgnoreCase)
        || name.Equals("regularMarketDayHigh", StringComparison.OrdinalIgnoreCase);

    private static bool HasPriceMetadataName(HtmlNode node) =>
        IsPriceMetadataName(node.GetAttributeValue("itemprop", string.Empty))
        || IsPriceMetadataName(node.GetAttributeValue("property", string.Empty))
        || IsPriceMetadataName(node.GetAttributeValue("name", string.Empty));

    private static bool IsPriceMetadataName(string value) =>
        value.Equals("price", StringComparison.OrdinalIgnoreCase)
        || value.Equals("product:price:amount", StringComparison.OrdinalIgnoreCase)
        || value.Equals("og:price:amount", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> ExtractValuesAfterCotationLabels(HtmlDocument doc)
    {
        var cells = doc.DocumentNode.SelectNodes("//td|//th");
        if (cells is null)
        {
            yield break;
        }

        foreach (var cell in cells)
        {
            if (IsHidden(cell))
            {
                continue;
            }

            if (HasCotationLabelText(cell))
            {
                foreach (var text in ExtractPriceTexts(cell))
                {
                    yield return text;
                }
            }

            if (!IsCotationLabel(cell.InnerText))
            {
                continue;
            }

            var valueCell = cell.SelectSingleNode("following-sibling::*[self::td or self::th][1]");
            foreach (var text in ExtractPriceTexts(valueCell))
            {
                yield return text;
            }
        }
    }

    private static bool HasCotationLabelText(HtmlNode cell) =>
        cell.DescendantsAndSelf()
            .Where(node => node.NodeType == HtmlNodeType.Text)
            .Any(node => IsCotationLabel(node.InnerText) || StartsWithCotationLabel(node.InnerText));

    private static bool StartsWithCotationLabel(string value)
    {
        var separatorIndex = value.IndexOf(':');
        if (separatorIndex > 0 && IsCotationLabel(value[..separatorIndex]))
        {
            return true;
        }

        var priceStartIndex = FindInlinePriceStart(value);
        return priceStartIndex > 0 && IsCotationLabel(value[..priceStartIndex]);
    }

    private static int FindInlinePriceStart(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsDigit(value[index]) || IsCurrencyMarkerStart(value, index))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsCurrencyMarkerStart(string value, int index) =>
        StartsWithBrlMarker(value, index) || StartsWithRealMarker(value, index);

    private static bool StartsWithBrlMarker(string value, int index) =>
        value.Length - index >= 3
        && string.Compare(value, index, "BRL", 0, 3, ignoreCase: true, CultureInfo.InvariantCulture) == 0;

    private static bool StartsWithRealMarker(string value, int index)
    {
        if (char.ToUpperInvariant(value[index]) != 'R')
        {
            return false;
        }

        var nextIndex = index + 1;
        while (nextIndex < value.Length && char.IsWhiteSpace(value[nextIndex]))
        {
            nextIndex++;
        }

        return nextIndex < value.Length && value[nextIndex] == '$';
    }

    private static IEnumerable<string> ExtractPriceTexts(HtmlNode? valueCell)
    {
        if (valueCell is null || IsHidden(valueCell))
        {
            yield break;
        }

        foreach (var attributeText in ExtractPriceAttributes(valueCell))
        {
            yield return attributeText;
        }

        var priceSpans = valueCell.SelectNodes(".//span[contains(concat(' ', normalize-space(@class), ' '), ' txt ')]");
        if (priceSpans is not null)
        {
            foreach (var span in priceSpans)
            {
                if (IsHidden(span))
                {
                    continue;
                }

                var spanText = span.InnerText.Trim();
                if (!string.IsNullOrWhiteSpace(spanText))
                {
                    yield return spanText;
                }
            }
        }

        var cellText = valueCell.InnerText.Trim();
        if (!string.IsNullOrWhiteSpace(cellText))
        {
            yield return cellText;
        }
    }

    private static IEnumerable<string> ExtractPriceAttributes(HtmlNode valueCell)
    {
        foreach (var node in valueCell.DescendantsAndSelf())
        {
            if (IsHidden(node))
            {
                continue;
            }

            foreach (var attributeName in PriceAttributeNames)
            {
                var attributeValue = node.GetAttributeValue(attributeName, string.Empty).Trim();
                if (!string.IsNullOrWhiteSpace(attributeValue))
                {
                    yield return attributeValue;
                }
            }
        }
    }

    private static bool IsCotationLabel(string value)
    {
        var normalized = NormalizeLabel(value);
        var withoutCurrencySuffix = RemoveCurrencySuffix(normalized);

        return IsKnownCotationLabel(normalized)
            || IsKnownCotationLabel(withoutCurrencySuffix);
    }

    private static bool IsKnownCotationLabel(string normalized) =>
        normalized is "cotacao"
            or "cotacaoatual"
            or "currentprice"
            or "currentquote"
            or "ultimo"
            or "ultimacotacao"
            or "ultimopreco"
            or "ultimovalor"
            or "last"
            or "lastprice"
            or "marketprice"
            or "closingprice"
            or "preco"
            or "precoatual"
            or "precodefechamento"
            or "price"
            or "quote"
            or "quoteprice"
            or "valor"
            or "valoratual"
            or "fechamento";

    private static string RemoveCurrencySuffix(string value)
    {
        if (value.EndsWith("brl", StringComparison.Ordinal))
        {
            return value[..^3];
        }

        return value.EndsWith('r')
            ? value[..^1]
            : value;
    }

    private static string NormalizeLabel(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var chars = decomposed
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Where(char.IsLetterOrDigit);

        return string.Concat(chars).ToLowerInvariant();
    }

    private static bool IsHidden(HtmlNode node)
    {
        for (var current = node; current is not null; current = current.ParentNode)
        {
            if (current.Attributes["hidden"] is not null
                || string.Equals(current.GetAttributeValue("aria-hidden", string.Empty), "true", StringComparison.OrdinalIgnoreCase)
                || HasHiddenClass(current.GetAttributeValue("class", string.Empty))
                || HasHiddenStyle(current.GetAttributeValue("style", string.Empty)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasHiddenClass(string classValue)
    {
        var classNames = classValue.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return classNames.Any(className =>
            HiddenClassNames.Contains(className, StringComparer.OrdinalIgnoreCase));
    }

    private static bool HasHiddenStyle(string style)
    {
        var normalized = RemoveWhitespace(style).ToLowerInvariant();
        return normalized.Contains("display:none", StringComparison.Ordinal)
            || normalized.Contains("visibility:hidden", StringComparison.Ordinal);
    }

    private static string RemoveWhitespace(string value) =>
        string.Concat(value.Where(c => !char.IsWhiteSpace(c)));
}

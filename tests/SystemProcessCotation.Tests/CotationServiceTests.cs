using System.Net;

namespace SystemProcessCotation.Tests;

public class CotationServiceTests
{
    [Fact]
    public void Constructor_ThrowsForNullHttpClient()
    {
        Assert.Throws<ArgumentNullException>(() => new global::CotationService(null!));
    }

    [Fact]
    public async Task GetCotationAsync_HonorsCancellationBeforeValidatingTheSymbol()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            throw new InvalidOperationException("HTTP should not be called after cancellation.")));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new global::CotationService(client).GetCotationAsync("invalid symbol", cancellation.Token));
    }

    [Fact]
    public async Task GetCotationAsync_ParsesBrazilianPriceAndNormalizesSymbol()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td class="data destaque w3"><span class="txt">1.234,56</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync(" petr4 ");

        Assert.Equal("PETR4", result.Symbol);
        Assert.Equal(1234.56, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromSemanticTestId()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <span data-testid="market-price">31,42</span>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("cotacao-atual")]
    [InlineData("preco-mercado")]
    [InlineData("valor-atual")]
    public async Task GetCotationAsync_ParsesPriceFromPortugueseSemanticTestId(string testId)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html><body><span data-testid="{testId}">31,42</span></body></html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_SendsFundamentusRequestHeaders()
    {
        string? requestUri = null;
        string? userAgent = null;
        string? acceptLanguage = null;
        string? accept = null;

        using var client = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requestUri = request.RequestUri?.ToString();
            userAgent = string.Join(" ", request.Headers.GetValues("User-Agent"));
            acceptLanguage = string.Join(",", request.Headers.GetValues("Accept-Language"));
            accept = string.Join(",", request.Headers.GetValues("Accept"));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            };
        }));
        var service = new global::CotationService(client);

        await service.GetCotationAsync(" petr4 ");

        Assert.Equal("https://www.fundamentus.com.br/detalhes.php?papel=PETR4", requestUri);
        Assert.Contains("Mozilla/5.0", userAgent);
        Assert.Contains("pt-BR", acceptLanguage);
        Assert.Contains("text/html", accept);
    }

    [Fact]
    public async Task GetCotationAsync_NormalizesB3SuffixBeforeRequest()
    {
        string? requestUri = null;

        using var client = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requestUri = request.RequestUri?.ToString();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            };
        }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync(" petr4.sa ");

        Assert.Equal("PETR4", result.Symbol);
        Assert.Equal("https://www.fundamentus.com.br/detalhes.php?papel=PETR4", requestUri);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCurrencyFormattedPrice()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span class="txt">R$ 1.234,56</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(1234.56, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromDataAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span class="txt" data-price="31,42"></span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("data-current-price")]
    [InlineData("data-last-price")]
    [InlineData("data-market-price")]
    [InlineData("data-quote")]
    public async Task GetCotationAsync_ParsesPriceFromSemanticDataAttribute(string attribute)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html><body><table><tr><td>Cotação</td><td><span {attribute}="31,42"></span></td></tr></table></body></html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("aria-label")]
    [InlineData("title")]
    public async Task GetCotationAsync_ParsesPriceFromAccessibleAttribute(string attribute)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span {attribute}="Cotação R$ 31,42"></span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromMetaContent()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><meta itemprop="price" content="31.42"></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("itemprop", "price")]
    [InlineData("property", "product:price:amount")]
    [InlineData("property", "og:price:amount")]
    public async Task GetCotationAsync_ParsesPriceFromDocumentMetadata(string attribute, string value)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <head>
                        <meta {attribute}="{value}" content="31.42">
                      </head>
                      <body></body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromJsonLdOffer()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <head>
                        <script type="application/ld+json">
                          {
                            "@type": "Product",
                            "offers": {
                              "@type": "Offer",
                              "price": "31.42",
                              "priceCurrency": "BRL"
                            }
                          }
                        </script>
                      </head>
                      <body></body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCurrentPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html><head>
                      <script type="application/ld+json">{"@type":"Product","currentPrice":31.42}</script>
                    </head><body></body></html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html><head><script type="application/ld+json">{"lastPrice":"31,42"}</script></head></html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastTradePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastTradePrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastTradePriceOnlyFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastTradePriceOnly":31.42}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLatestPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"latestPrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesIexRealtimePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"iexRealtimePrice":31.42}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesMarketPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"marketPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesRegularMarketPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"regularMarketPrice":"31.42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPreviousCloseFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"previousClose":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesRegularMarketPreviousCloseFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"regularMarketPreviousClose":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesClosePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"closePrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCloseFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"close":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesOfficialCloseFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"officialClose":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesBidPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"bidPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesBidFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"bid":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAskPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"askPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAskFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"ask":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPostMarketPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"postMarketPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPreMarketPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"preMarketPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAveragePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"averagePrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesOpenPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"openPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesOpenFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"open":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesRegularMarketOpenFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"regularMarketOpen":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAfterHoursPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"afterHoursPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesDayLowFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"dayLow":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesDayHighFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"dayHigh":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesHighFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"high":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesRegularMarketDayLowFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"regularMarketDayLow":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesRegularMarketDayHighFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"regularMarketDayHigh":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesFiftyTwoWeekLowFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"fiftyTwoWeekLow":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesFiftyTwoWeekHighFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"fiftyTwoWeekHigh":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTargetMeanPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"targetMeanPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_IgnoresMalformedJsonLdAndFallsBack()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <head>
                        <script type="application/ld+json">{ bad json</script>
                      </head>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_PrefersNestedPriceTextWhenCellHasVariation()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span class="txt">31,42</span><span>+0,50%</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ScansLaterPriceTextSpans()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>
                              <span class="txt"> </span>
                              <span class="txt">+0,50%</span>
                              <span class="txt">31,42</span>
                            </td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_FallsBackToCellTextWhenPriceSpanHasOnlyVariation()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span class="txt">+0,50%</span> 31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPlainCotationCell()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("display: none")]
    [InlineData("visibility: hidden")]
    public async Task GetCotationAsync_IgnoresHiddenCotationRows(string hiddenStyle)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr style="{hiddenStyle}">
                            <td>Cotação</td>
                            <td>0,01</td>
                          </tr>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("d-none")]
    [InlineData("visually-hidden")]
    public async Task GetCotationAsync_IgnoresHiddenCotationRowsByClass(string hiddenClass)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr class="{hiddenClass}">
                            <td>Cotação</td>
                            <td>0,01</td>
                          </tr>
                          <tr>
                            <td>Cotação</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesHeaderCotationLabel()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <th>Cotação</th>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCotationLabelWithoutAccentOrCaseMatch()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>cotacao:</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCurrentCotationLabelVariant()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação atual</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesCotationLabelWithCurrencyUnit()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação (R$)</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesGenericValueLabel()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                <table><tr><th>Valor</th><td>31,42</td></tr></table>
                """)
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("Último")]
    [InlineData("Preço (R$)")]
    [InlineData("Preço atual")]
    [InlineData("Valor atual")]
    [InlineData("Último preço")]
    [InlineData("Ultimo valor")]
    [InlineData("Fechamento")]
    [InlineData("Preço de fechamento")]
    public async Task GetCotationAsync_ParsesCurrentPriceLabelVariants(string label)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>{label}</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("Quote")]
    [InlineData("Current price")]
    [InlineData("Last price")]
    [InlineData("Market price (BRL)")]
    [InlineData("Closing price")]
    public async Task GetCotationAsync_ParsesEnglishPriceLabelVariants(string label)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>{label}</td>
                            <td>31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesInlineLabeledPriceCell()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td><span>Cotação:</span><span class="txt">31,42</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPlainInlineLabeledPriceCell()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação: 31,42</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Theory]
    [InlineData("Cotação R$ 31,42")]
    [InlineData("Cotação BRL 31,42")]
    [InlineData("Preço atual 31,42")]
    public async Task GetCotationAsync_ParsesInlineLabeledPriceWithoutColon(string labelAndPrice)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>{labelAndPrice}</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_FallsBackWhenLabeledCotationCellIsBlank()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td>   </td>
                            <td class="data destaque w3"><span class="txt">31,42</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_FallsBackWhenLabeledCotationCellIsMalformed()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td>Cotação</td>
                            <td><span class="txt">indisponível</span></td>
                          </tr>
                          <tr>
                            <td class="data destaque w3"><span class="txt">31,42</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_FallsBackToLaterHighlightedPriceCells()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td class="data destaque w3"><span class="txt">indisponível</span></td>
                          </tr>
                        </table>
                        <table>
                          <tr>
                            <td class="data destaque w3"><span class="txt">31,42</span></td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_FallsBackToHighlightedPriceCellTextWithoutSpan()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html>
                      <body>
                        <table>
                          <tr>
                            <td class="data destaque w3">31,42 +0,50%</td>
                          </tr>
                        </table>
                      </body>
                    </html>
                    """)
            }));
        var service = new global::CotationService(client);

        var result = await service.GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ThrowsWhenResponseIsNotSuccessful()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var service = new global::CotationService(client);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetCotationAsync("PETR4"));

        Assert.Contains("Erro ao buscar cotação", exception.Message);
    }

    [Fact]
    public async Task GetCotationAsync_RejectsEmptySymbol()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)));
        var service = new global::CotationService(client);

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetCotationAsync(" "));
    }

    [Theory]
    [InlineData("PETR 4")]
    [InlineData("PETR-4")]
    [InlineData("PETR4.BR")]
    public async Task GetCotationAsync_RejectsSymbolsWithInvalidCharacters(string symbol)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            throw new InvalidOperationException("HTTP should not be called for invalid symbols.")));
        var service = new global::CotationService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => service.GetCotationAsync(symbol));

        Assert.Contains("letras e números", exception.Message);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesExtendedMarketPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"extendedMarketPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesDelayedPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"delayedPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesSettlementPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"settlementPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesNavPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"navPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesIndicativePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"indicativePrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTargetHighPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"targetHighPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTargetLowPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"targetLowPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTargetMedianPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"targetMedianPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTargetPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"targetPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesFairValueFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"fairValue":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAuctionPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"auctionPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesIndicativeMatchPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"indicativeMatchPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTheoreticalPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"theoreticalPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesClosingAuctionPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"closingAuctionPrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastAuctionPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastAuctionPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAdjustedCloseFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"adjustedClose":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesAdjustedClosePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"adjustedClosePrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPreviousClosePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"previousClosePrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesClosingPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"closingPrice":31.42}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesTradePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"tradePrice":"31,42"}</script>""")
        }));
        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastSalePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastSalePrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesMarkPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"markPrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesReferencePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"referencePrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesBenchmarkPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"benchmarkPrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastSaleFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastSale":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneDataPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneCurrentPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-current-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneLastPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-last-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneMarketPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-market-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneQuoteAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-quote="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneValueAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-value="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneBidAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-bid="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneAskAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-ask="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneCloseAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-close="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneSettlementAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-settlement="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneSettlementPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-settlement-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneNavPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-nav-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneIndicativePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-indicative-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneAveragePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-average-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneVwapPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-vwap-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneOpenAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-open="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneHighAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-high="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneLowAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-low="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandalonePreviousCloseAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-previous-close="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneAdjustedCloseAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-adjusted-close="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneLastAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-last="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneCurrentAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-current="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneClosingPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-closing-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneOpeningPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-opening-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneFinalPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-final-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandalonePriceValueAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-price-value="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneLastTradePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-last-trade-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneRegularMarketPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-regular-market-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandalonePostMarketPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-post-market-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandalonePreMarketPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-pre-market-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneAfterHoursPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-after-hours-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneDelayedPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-delayed-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneLastTradeAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-last-trade="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneClosePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-close-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneOpenPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-open-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneRegularMarketPreviousCloseAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-regular-market-previous-close="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneRegularMarketDayHighAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-regular-market-day-high="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneRegularMarketDayLowAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-regular-market-day-low="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneFiftyTwoWeekHighAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-fifty-two-week-high="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneFiftyTwoWeekLowAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-fifty-two-week-low="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandalonePreviousClosePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-previous-close-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneQuotePriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-quote-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesPriceFromStandaloneStockPriceAttribute()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<span data-stock-price="31,42"></span>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesWeightedAveragePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"weightedAveragePrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesVolumeWeightedAveragePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"volumeWeightedAveragePrice":31.42}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesMidPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"midPrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastClosePriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastClosePrice":31.42}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    [Fact]
    public async Task GetCotationAsync_ParsesLastClosingPriceFromJsonLd()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<script type="application/ld+json">{"lastClosingPrice":"31,42"}</script>""")
        }));

        var result = await new global::CotationService(client).GetCotationAsync("PETR4");

        Assert.Equal(31.42, result.Price);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _factory;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> factory)
        {
            _factory = factory;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_factory(request));
    }
}

using Microsoft.Extensions.Logging;

/// <summary>
/// Regra de negócio pura: decide se a cotação dispara um alerta de compra ou venda.
/// A deduplicação (preço mudou + cooldown) ficou a cargo do <see cref="IAlertStateStore"/>,
/// consumido pelo <see cref="TradingWorker"/>.
/// </summary>
public class TradingService : ITradingService
{
    private readonly ILogger<TradingService> _logger;

    public TradingService(ILogger<TradingService> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public Task<TradingAlert?> AnalyzeCotationAsync(CotationResult cotation, TradingSettings settings, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(cotation);
        ArgumentNullException.ThrowIfNull(settings);

        if (!cotation.IsValid)
        {
            return Task.FromResult<TradingAlert?>(null);
        }

        if (!HasValidThresholds(settings))
        {
            _logger.LogWarning("Configuração de preços inválida; cotação ignorada.");
            return Task.FromResult<TradingAlert?>(null);
        }

        var symbol = StockSymbol.NormalizeOrThrow(cotation.Symbol);
        if (!string.IsNullOrWhiteSpace(settings.StockSymbol))
        {
            if (!StockSymbol.TryNormalize(settings.StockSymbol, out var configuredSymbol))
            {
                _logger.LogWarning("Ativo configurado inválido; cotação ignorada.");
                return Task.FromResult<TradingAlert?>(null);
            }

            if (!string.Equals(symbol, configuredSymbol, StringComparison.Ordinal))
            {
                _logger.LogDebug(
                    "Cotação de {Symbol} ignorada porque o ativo configurado é {ConfiguredSymbol}.",
                    symbol,
                    configuredSymbol);
                return Task.FromResult<TradingAlert?>(null);
            }
        }

        if (cotation.Price < settings.PriceToBuy && cotation.Price < settings.PriceToSell)
        {
            _logger.LogWarning("Informe preços de compra/venda em torno do preço atual do ativo para alertas mais consistentes.");
        }

        TradingAlert? alert = null;
        if (cotation.Price >= settings.PriceToSell)
        {
            alert = new TradingAlert
            {
                Type = AlertType.Sell,
                Symbol = symbol,
                CurrentPrice = cotation.Price,
                TargetPrice = settings.PriceToSell,
                Timestamp = cotation.Timestamp
            };
            _logger.LogInformation("VENDA: {Symbol} R$ {Price:F2} (alvo: R$ {Target:F2})", symbol, cotation.Price, settings.PriceToSell);
        }
        else if (cotation.Price <= settings.PriceToBuy)
        {
            alert = new TradingAlert
            {
                Type = AlertType.Buy,
                Symbol = symbol,
                CurrentPrice = cotation.Price,
                TargetPrice = settings.PriceToBuy,
                Timestamp = cotation.Timestamp
            };
            _logger.LogInformation("COMPRA: {Symbol} R$ {Price:F2} (alvo: R$ {Target:F2})", symbol, cotation.Price, settings.PriceToBuy);
        }

        return Task.FromResult(alert);
    }

    private static bool HasValidThresholds(TradingSettings settings) =>
        double.IsFinite(settings.PriceToSell)
        && double.IsFinite(settings.PriceToBuy)
        && settings.PriceToSell > settings.PriceToBuy
        && settings.PriceToBuy > 0;
}

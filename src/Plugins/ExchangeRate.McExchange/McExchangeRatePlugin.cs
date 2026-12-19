using Grand.Infrastructure.Plugins;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Grand.Plugin.Tests")]
[assembly: InternalsVisibleTo("Grand.Modules.Tests")]

namespace ExchangeRate.McExchange;

public class McExchangeRatePlugin : BasePlugin;
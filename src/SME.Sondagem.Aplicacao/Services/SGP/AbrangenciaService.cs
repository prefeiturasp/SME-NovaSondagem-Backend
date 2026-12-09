using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using SME.Sondagem.Aplicacao.Interfaces.Services;
using SME.Sondagem.Dados.Interfaces;
using SME.Sondagem.Dominio.Constantes;
using SME.Sondagem.Infra.Services;
using SME.Sondagem.Infrastructure.Services;
using System.Net;

namespace SME.Sondagem.Aplicacao.Services.SGP
{
    public class AbrangenciaService : IAbrangenciaService
    {
        private const int CACHE_ABRANGENCIA_TURMA_MINUTOS = 15;

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IRepositorioCache _repositorioCache;
        private readonly IPerfilService _perfilService;

        private static readonly HashSet<Guid> PerfisSemAbrangenciaRelatorio =
        [
            Guid.Parse("59e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("51e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("5ae1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("58e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("52e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("55e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("5be1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("57e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("56e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("53e1e074-37d6-e911-abd6-f81654fe895d"),
            Guid.Parse("54e1e074-37d6-e911-abd6-f81654fe895d")
        ];

        public AbrangenciaService(
            IHttpClientFactory httpClientFactory,
            IHttpContextAccessor httpContextAccessor,
            IRepositorioCache repositorioCache,
            IPerfilService perfilService)
        {
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
            _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
            _repositorioCache = repositorioCache ?? throw new ArgumentNullException(nameof(repositorioCache));
            _perfilService = perfilService ?? throw new ArgumentNullException(nameof(perfilService));
        }

        public async Task<bool> DeveIgnorarAbrangenciaAsync(string? perfil = null, CancellationToken cancellationToken = default)
        {
            var perfilIdString = !string.IsNullOrWhiteSpace(perfil)
                ? perfil
                : _httpContextAccessor.HttpContext?.User?.FindFirst("perfil")?.Value;

            if (!Guid.TryParse(perfilIdString, out var perfilId))
                return false;

            if (PerfisSemAbrangenciaRelatorio.Contains(perfilId))
                return true;

            var perfilInfo = await _perfilService.ObterPerfilPorIdAsync(perfilId, cancellationToken);

            return perfilInfo is not null &&
                   (perfilInfo.AcessoIrrestrito || perfilInfo.TipoValidacao == "AcessoTotal");
        }

        public async Task<(List<string> Dres, List<string> Ues, List<string> Turmas)> ObterAbrangenciaCompletaAsync(
            AbrangenciaFiltroQuery filtro, CancellationToken cancellationToken = default)
        {
            var (loginCtx, perfilCtx) = ObterLoginEPerfil();
            var login = !string.IsNullOrWhiteSpace(filtro.Rf) ? filtro.Rf : loginCtx;
            var perfil = !string.IsNullOrWhiteSpace(filtro.Perfil) ? filtro.Perfil : perfilCtx;

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(perfil))
                return ([], [], []);

            var chave = string.Format(NomeChaveCache.ABRANGENCIA_COMPLETA_USUARIO, login, perfil, filtro.AnoLetivo, filtro.Modalidade, filtro.CodigoDre ?? "all", filtro.CodigoUe ?? "all", filtro.Semestre, filtro.CodigoTurma ?? "all");
            var url = string.Format(ServicoSgpConstants.URL_ABRANGENCIA_COMPLETA, login, perfil, filtro.AnoLetivo, filtro.Modalidade);

            if (!string.IsNullOrEmpty(filtro.CodigoDre))
                url += $"&codigoDre={filtro.CodigoDre}";

            if (!string.IsNullOrEmpty(filtro.CodigoUe))
                url += $"&codigoUe={filtro.CodigoUe}";

            if (!string.IsNullOrEmpty(filtro.CodigoTurma))
                url += $"&codigoTurma={filtro.CodigoTurma}";

            url += $"&semestre={filtro.Semestre}";
            url += "&includeTurmas=true";

            int? minutosParaExpirar = string.IsNullOrEmpty(filtro.CodigoTurma)
                ? null
                : CACHE_ABRANGENCIA_TURMA_MINUTOS;

            var json = await ObterJsonComCacheAsync(chave, url, minutosParaExpirar, cancellationToken)
                ?? throw new InvalidOperationException("Falha ao obter abrangência do SGP. Tente novamente.");

            if (string.IsNullOrWhiteSpace(json))
                return ([], [], []);

            var resultado = JsonConvert.DeserializeObject<dynamic>(json);

            var dres = ((IEnumerable<dynamic>)resultado!.dres)
                .Select(d => (string)d.codigo)
                .ToList();

            var ues = ((IEnumerable<dynamic>)resultado!.ues)
                .Select(u => (string)u.codigo)
                .ToList();

            var turmas = ((IEnumerable<dynamic>)resultado!.turmas)
                .Select(t => (string)t.codigo)
                .ToList();

            return (dres, ues, turmas);
        }

        private (string? login, string? perfil) ObterLoginEPerfil()
        {
            var usuario = _httpContextAccessor.HttpContext?.User;
            if (usuario == null || !usuario.Identity!.IsAuthenticated)
                return (null, null);
            return (usuario.FindFirst("rf")?.Value, usuario.FindFirst("perfil")?.Value);
        }

        private async Task<string?> ObterJsonComCacheAsync(
            string chave,
            string url,
            int? minutosParaExpirar,
            CancellationToken cancellationToken)
        {
            var cacheRedis = await _repositorioCache.ObterRedisToJsonAsync(chave);
            if (!string.IsNullOrEmpty(cacheRedis))
                return cacheRedis;

            var httpClient = _httpClientFactory.CreateClient(ServicoSgpConstants.SERVICO);
            var response = await httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
                return null;

            if (response.StatusCode == HttpStatusCode.NoContent)
                return string.Empty;

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            if (minutosParaExpirar.HasValue)
                await _repositorioCache.SalvarRedisToJsonAsync(chave, json, minutosParaExpirar.Value);
            else
                await _repositorioCache.SalvarRedisToJsonAsync(chave, json);

            return json;
        }
    }
}

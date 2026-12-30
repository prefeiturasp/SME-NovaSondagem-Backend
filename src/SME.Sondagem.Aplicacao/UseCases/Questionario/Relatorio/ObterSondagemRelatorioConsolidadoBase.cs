using SME.Sondagem.Aplicacao.Agregadores;
using SME.Sondagem.Aplicacao.Interfaces.Services;
using SME.Sondagem.Dados.Interfaces.Elastic;
using SME.Sondagem.Dominio;
using SME.Sondagem.Dominio.Constantes.MensagensNegocio;
using SME.Sondagem.Dominio.Enums;
using SME.Sondagem.Infrastructure.Dtos.Relatorio;

namespace SME.Sondagem.Aplicacao.UseCases.Questionario.Relatorio;

public abstract class ObterSondagemRelatorioConsolidadoBase
{
    protected readonly RepositoriosSondagem RepositorioSondagem;
    protected readonly IRepositorioElasticTurma RepositorioElasticTurma;
    private readonly IAbrangenciaService _abrangenciaService;

    protected ObterSondagemRelatorioConsolidadoBase(
        RepositoriosSondagem repositorioSondagem,
        IRepositorioElasticTurma repositorioElasticTurma,
        IAbrangenciaService abrangenciaService)
    {
        RepositorioSondagem = repositorioSondagem ?? throw new ArgumentNullException(nameof(repositorioSondagem));
        RepositorioElasticTurma = repositorioElasticTurma ?? throw new ArgumentNullException(nameof(repositorioElasticTurma));
        _abrangenciaService = abrangenciaService ?? throw new ArgumentNullException(nameof(abrangenciaService));
    }

    protected abstract string TituloSemDados { get; }
    protected abstract string ObterTitulo(int anoLetivo);
    protected abstract RelatorioConsolidadoQuestaoDto ProcessarQuestao(int questaoId, string questaoNome, List<RelatorioRespostaAlunoDto> respostas);

    public async Task<RelatorioConsolidadoSondagemDto> ObterSondagemRelatorio(FiltroConsolidadoDto filtro, CancellationToken cancellationToken)
    {
        var respostas = await ObterRespostasFiltradasAsync(filtro, cancellationToken);

        if (respostas.Count == 0)
            return new RelatorioConsolidadoSondagemDto { Titulo = TituloSemDados };

        return ConstruirRelatorio(ObterTitulo(filtro.AnoLetivo), respostas, ProcessarQuestao);
    }

    private async Task<List<RelatorioRespostaAlunoDto>> ObterRespostasFiltradasAsync(FiltroConsolidadoDto filtro, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(filtro.Ue) && string.IsNullOrWhiteSpace(filtro.Dre))
            throw new ArgumentException("UE informada sem DRE correspondente.");

        if (filtro.Modalidade == (int)Modalidade.EJA && !filtro.BimestreId.HasValue && filtro.SemestreId is not 1 and not 2)
            throw new RegraNegocioException(MensagemNegocioComuns.SEMESTRE_OBRIGATORIO_EJA, 400);

        filtro.AcessoIrrestrito = await _abrangenciaService.DeveIgnorarAbrangenciaAsync(filtro.Perfil, cancellationToken);

        if (!filtro.AcessoIrrestrito)
        {
            var (dres, ues, turmas) = await _abrangenciaService.ObterAbrangenciaCompletaAsync(
                new AbrangenciaFiltroQuery(filtro.AnoLetivo, filtro.Modalidade, filtro.Dre, filtro.Ue, filtro.SemestreId, filtro.Rf, filtro.Perfil), cancellationToken);

            if (string.IsNullOrWhiteSpace(filtro.Dre))
                filtro.DresAbrangencia = dres;

            if (string.IsNullOrWhiteSpace(filtro.Ue))
                filtro.UesAbrangencia = ues;

            filtro.TurmasAbrangencia = turmas;
        }

        var respostasBrutas = await RepositorioSondagem.RepositorioRespostaAluno.ObterRespostasParaRelatorioConsolidadoAsync(filtro, cancellationToken);
        var respostas = respostasBrutas?.ToList() ?? [];

        if (respostas.Count > 0 && filtro.AnoTurma != null && filtro.AnoTurma.Count > 0)
            respostas = await FiltrarPorAnoTurmaAsync(respostas, filtro, cancellationToken);

        return [.. respostas.OrderBy(r => r.AnoTurma)];
    }

    private static RelatorioConsolidadoSondagemDto ConstruirRelatorio(
        string titulo,
        List<RelatorioRespostaAlunoDto> respostas,
        Func<int, string, List<RelatorioRespostaAlunoDto>, RelatorioConsolidadoQuestaoDto> processarQuestao)
    {
        var relatorio = new RelatorioConsolidadoSondagemDto
        {
            Titulo = titulo,
            Questoes = [.. respostas
                .GroupBy(r => new { r.QuestaoId, r.QuestaoNome })
                .OrderBy(g => g.Min(r => r.AnoTurma))
                .ThenBy(g => g.Key.QuestaoId)
                .Select(g => processarQuestao(g.Key.QuestaoId, g.Key.QuestaoNome, [.. g]))]
        };

        return relatorio;
    }

    protected static RelatorioConsolidadoQuestaoDto ConstruirQuestaoDto(
        int questaoId,
        string questaoNome,
        List<RelatorioRespostaAlunoDto> respostasQuestao,
        Func<RelatorioOpcaoRespostaDto, List<RelatorioRespostaAlunoDto>, int, RelatorioConsolidadoRespostaDto> processarOpcao,
        Action<RelatorioConsolidadoQuestaoDto, List<RelatorioRespostaAlunoDto>, int>? adicionarTotais = null)
    {
        int total = SomarQuantidade(respostasQuestao);

        var questaoDto = new RelatorioConsolidadoQuestaoDto
        {
            QuestaoId = questaoId,
            QuestaoNome = questaoNome,
            TotalEstudantes = total
        };

        var opcoes = respostasQuestao
            .FirstOrDefault(r => r.OpcoesDisponiveis != null && r.OpcoesDisponiveis.Any())
            ?.OpcoesDisponiveis?.OrderBy(o => o.Ordem).ToList() ?? [];

        var listaRespostas = opcoes
            .Select(opcao => processarOpcao(opcao, respostasQuestao, total))
            .ToList();

        questaoDto.Respostas = listaRespostas;
        questaoDto.PercentualTotal = Math.Min(Math.Round(listaRespostas.Sum(r => r.Percentual)), 100);

        adicionarTotais?.Invoke(questaoDto, respostasQuestao, total);

        return questaoDto;
    }

    protected static RelatorioConsolidadoRespostaDto ConstruirRespostaDto(
        RelatorioOpcaoRespostaDto opcao,
        List<RelatorioRespostaAlunoDto> respostasQuestao,
        int totalRespostasQuestao,
        Action<RelatorioConsolidadoRespostaDto, List<RelatorioRespostaAlunoDto>, int>? adicionarAgrupamento = null)
    {
        var respostasDestaOpcao = respostasQuestao
            .Where(r => r.OpcaoRespostaId == opcao.Id
                || (r.OpcaoRespostaId == null && EhOpcaoSemPreenchimento(opcao)))
            .ToList();
        int totalOpcao = SomarQuantidade(respostasDestaOpcao);

        var dto = new RelatorioConsolidadoRespostaDto
        {
            Resposta = EhOpcaoSemPreenchimento(opcao) ? "Vazio" : opcao.Descricao,
            Ordem = opcao.Ordem,
            CorFundo = opcao.CorFundo,
            CorTexto = opcao.CorTexto,
            Total = totalOpcao,
            Percentual = CalcularPercentual(totalOpcao, totalRespostasQuestao)
        };

        adicionarAgrupamento?.Invoke(dto, respostasDestaOpcao, totalRespostasQuestao);

        return dto;
    }

    protected static double CalcularPercentual(int quantidade, int total)
        => total > 0 ? Math.Min(Math.Round((double)quantidade / total * 100, 2), 100) : 0;

    private static bool EhOpcaoSemPreenchimento(RelatorioOpcaoRespostaDto opcao) =>
        string.Equals(opcao.Descricao, "Sem preenchimento", StringComparison.OrdinalIgnoreCase);

    protected static int SomarQuantidade(IEnumerable<RelatorioRespostaAlunoDto> respostas)
        => respostas.Sum(r => r.Quantidade);

    private async Task<List<RelatorioRespostaAlunoDto>> FiltrarPorAnoTurmaAsync(
        List<RelatorioRespostaAlunoDto> respostas,
        FiltroConsolidadoDto filtro,
        CancellationToken cancellationToken)
    {
        var anosTurmaStr = filtro.AnoTurma!.Select(a => a.ToString()).ToList();

        var turmasElastic = await RepositorioElasticTurma.ObterTurmasPorAnoLetivoModalidadeEAnoTurmaAsync(
            filtro.AnoLetivo,
            filtro.Modalidade,
            anosTurmaStr,
            cancellationToken);

        var codigosTurmaFiltro = turmasElastic.Select(t => t.CodigoTurma.ToString()).ToHashSet();

        return [.. respostas.Where(r => r.TurmaId != null && codigosTurmaFiltro.Contains(r.TurmaId))];
    }
}

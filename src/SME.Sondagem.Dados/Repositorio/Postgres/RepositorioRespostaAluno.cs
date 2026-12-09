using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using SME.Sondagem.Dados.Contexto;
using SME.Sondagem.Dados.Interfaces;
using SME.Sondagem.Dados.Interfaces.Auditoria;
using SME.Sondagem.Dominio.Entidades.Sondagem;
using SME.Sondagem.Dominio.Enums;
using SME.Sondagem.Dominio.Strategies.Bimestre;
using SME.Sondagem.Infra.Contexto;
using SME.Sondagem.Infrastructure.Dtos;
using SME.Sondagem.Infrastructure.Dtos.Relatorio;

namespace SME.Sondagem.Dados.Repositorio.Postgres;

public class RepositorioRespostaAluno : RepositorioBase<RespostaAluno>, IRepositorioRespostaAluno
{
    public RepositorioRespostaAluno(SondagemDbContext context, IServicoAuditoria servicoAuditoria, ContextoBase contextoBase) : base(context,
        servicoAuditoria, contextoBase)
    {
    }
    public async Task<bool> VerificarAlunoTemRespostaPorTipoQuestaoAsync(int alunoId, TipoQuestao tipoQuestao,
        CancellationToken cancellationToken)
    {
        return await _context.RespostasAluno
            .AnyAsync(ra => ra.AlunoId == alunoId && ra.Questao.Tipo == tipoQuestao, cancellationToken);
    }

    public async Task<Dictionary<int, bool>> VerificarAlunosPossuiLinguaPortuguesaAsync(
        List<int> alunosIds,
        Dominio.Entidades.Questionario.Questao? questao,
        string turmaId,
        CancellationToken cancellationToken)
    {
        var respostas = new List<int>();

        if (questao is not null)
        {
            respostas = await _context.RespostasAluno
            .Include(ra => ra.Questao)
            .Where(ra => ra.AlunoId > 0
                && alunosIds.Contains(ra.AlunoId)
                && ra.TurmaId == turmaId
                && ra.Questao.Tipo == TipoQuestao.LinguaPortuguesaSegundaLingua
                && ra.QuestaoId == questao.Id
                && ra.OpcaoResposta.DescricaoOpcaoResposta.ToLower() == "sim")
            .Select(ra => ra.AlunoId)
            .Distinct()
            .ToListAsync(cancellationToken);
        }

        return alunosIds
            .Distinct()
            .ToDictionary(
                alunoId => alunoId,
                alunoId => respostas.Contains(alunoId)
            );
    }


    public async Task<IEnumerable<RespostaAluno>> ObterRespostasPorSondagemEAlunosAsync(
        int sondagemId,
        string turmaId,
        IEnumerable<int> alunosIds,
        IEnumerable<int> questoesIds,
        CancellationToken cancellationToken = default)
    {
        var alunosIdsList = alunosIds.ToList();
        var questoesIdsList = questoesIds.ToList();

        if (alunosIdsList.Count == 0 || questoesIdsList.Count == 0)
            return [];

        return await _context.RespostasAluno
            .AsNoTracking()
            .Where(ra => !ra.Excluido && ra.SondagemId == sondagemId
                                  && ra.TurmaId == turmaId
                                  && alunosIdsList.Contains(ra.AlunoId)
                                  && questoesIdsList.Contains(ra.QuestaoId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IEnumerable<RelatorioRespostaAlunoDto>> ObterRespostasParaRelatorioConsolidadoAsync(FiltroConsolidadoDto filtro, CancellationToken cancellationToken = default)
    {
        var query = _context.RespostasAluno
            .Where(ra => !ra.Excluido && (ra.OpcaoResposta == null || !ra.OpcaoResposta.Excluido) && ra.Questao.Tipo != TipoQuestao.LinguaPortuguesaSegundaLingua)
            .Where(ra => _context.Sondagens.Any(s => s.Id == ra.SondagemId))
            .AsNoTracking();

        query = AplicarFiltrosRelatorioConsolidado(query, filtro);

        var agruparPorTurma = filtro.AnoTurma != null && filtro.AnoTurma.Count > 0;

        var agrupados = await query
            .GroupBy(ra => new
            {
                ra.QuestaoId,
                QuestaoNome = ra.Questao.Nome,
                ra.AnoTurma,
                ra.AnoLetivo,
                ra.OpcaoRespostaId,
                OpcaoRespostaDescricao = ra.OpcaoResposta != null ? ra.OpcaoResposta.DescricaoOpcaoResposta : null,
                OpcaoRespostaLegenda = ra.OpcaoResposta != null ? ra.OpcaoResposta.Legenda : null,
                ra.BimestreId,
                ra.RacaCorId,
                ra.GeneroSexoId,
                TurmaId = agruparPorTurma ? ra.TurmaId : null
            })
            .Select(g => new
            {
                g.Key.QuestaoId,
                g.Key.QuestaoNome,
                g.Key.AnoTurma,
                g.Key.AnoLetivo,
                g.Key.OpcaoRespostaId,
                g.Key.OpcaoRespostaDescricao,
                g.Key.OpcaoRespostaLegenda,
                g.Key.BimestreId,
                g.Key.RacaCorId,
                g.Key.GeneroSexoId,
                g.Key.TurmaId,
                Quantidade = g.Count()
            })
            .ToListAsync(cancellationToken);

        if (agrupados.Count == 0)
            return [];

        var opcoesPorQuestao = await ObterOpcoesPorQuestaoAsync(agrupados.Select(a => a.QuestaoId).Distinct().ToList(), cancellationToken);

        return agrupados.Select(a => new RelatorioRespostaAlunoDto
        {
            QuestaoId = a.QuestaoId,
            QuestaoNome = $"{a.QuestaoNome} ({a.AnoTurma}º ano)",
            AnoTurma = a.AnoTurma,
            AnoLetivo = a.AnoLetivo,
            OpcaoRespostaId = a.OpcaoRespostaId,
            OpcaoRespostaDescricao = a.OpcaoRespostaDescricao,
            OpcaoRespostaLegenda = a.OpcaoRespostaLegenda,
            BimestreId = a.BimestreId,
            RacaCorId = a.RacaCorId,
            GeneroSexoId = a.GeneroSexoId,
            TurmaId = a.TurmaId,
            Quantidade = a.Quantidade,
            OpcoesDisponiveis = opcoesPorQuestao.TryGetValue(a.QuestaoId, out var opcoes) ? opcoes : []
        }).ToList();
    }

    private async Task<Dictionary<int, List<RelatorioOpcaoRespostaDto>>> ObterOpcoesPorQuestaoAsync(List<int> questoesIds, CancellationToken cancellationToken)
    {
        var opcoes = await _context.QuestoesOpcoesResposta
            .AsNoTracking()
            .Where(qo => questoesIds.Contains(qo.QuestaoId))
            .OrderBy(qo => qo.QuestaoId)
            .ThenBy(qo => qo.Ordem)
            .ThenBy(qo => qo.Id)
            .Select(qo => new
            {
                qo.QuestaoId,
                Opcao = new RelatorioOpcaoRespostaDto
                {
                    Id = qo.OpcaoRespostaId,
                    Descricao = qo.OpcaoResposta.DescricaoOpcaoResposta,
                    Legenda = qo.OpcaoResposta.Legenda,
                    Ordem = qo.Ordem,
                    CorFundo = qo.OpcaoResposta.CorFundo,
                    CorTexto = qo.OpcaoResposta.CorTexto
                }
            })
            .ToListAsync(cancellationToken);

        return opcoes
            .GroupBy(o => o.QuestaoId)
            .ToDictionary(g => g.Key, g => g.Select(o => o.Opcao).ToList());
    }

    public async Task<Dictionary<(long CodigoAluno, long QuestaoId, int? BimestreId), RespostaAluno>>
        ObterRespostasAlunosPorQuestoesAsync(
            List<long> codigosAlunos,
            List<long> questoesIds,
            long sondagemId,
            string turmaId,
            CancellationToken cancellationToken = default)
    {
        var respostas = await _context.RespostasAluno
            .Where(r => r.AlunoId > 0
                        && codigosAlunos.Contains((long)r.AlunoId)
                        && questoesIds.Contains(r.QuestaoId)
                        && r.SondagemId == sondagemId
                        && r.TurmaId == turmaId
                        && !r.Excluido)
            .ToListAsync(cancellationToken);

        return respostas.ToDictionary(
            r => ((long)(r.AlunoId), (long)r.QuestaoId, r.BimestreId)
        );
    }


    public async Task<IEnumerable<ExtracaoConsultaSondagemLpEscritaDto>> ObterExtracaoDadosRespostasAsync(
        int modalidadeId,
        int componenteCurricularId,
        string dreId,
        CancellationToken cancellationToken = default)
    {
        return await _context.RespostasAluno
            .AsNoTracking()
            .Where(ra =>
                !ra.Excluido &&
                ra.DreId == dreId &&
                ra.Questao.Questionario.ModalidadeId.HasValue &&
                ra.Questao.Questionario.ModalidadeId.Value == modalidadeId &&
                ra.Questao.Questionario.ComponenteCurricularId == componenteCurricularId &&
                ra.Questao != null &&
                ra.Questao.Questionario != null &&
                ra.Questao.Questionario.ComponenteCurricular != null &&
                ra.Questao.Questionario.Proficiencia != null)
            .Include(ra => ra.Questao)
            .ThenInclude(q => q.Questionario)
            .ThenInclude(q2 => q2.ComponenteCurricular)
            .Include(ra => ra.Questao)
            .ThenInclude(q => q.Questionario)
            .ThenInclude(q2 => q2.Proficiencia)
            .Include(ra => ra.OpcaoResposta)
            .OrderBy(ra => ra.AlunoId)
            .ThenBy(ra => ra.QuestaoId)
            .Select(ra => new ExtracaoConsultaSondagemLpEscritaDto
            {
                CodigoEolEstudante = ra.AlunoId.ToString(),
                Questao = ra.Questao.Nome,
                Resposta = ra.OpcaoResposta != null ? ra.OpcaoResposta.DescricaoOpcaoResposta : null,
                Legenda = ra.OpcaoResposta != null ? ra.OpcaoResposta.Legenda : null,
                Bimestre = ra.BimestreId.HasValue ? ra.BimestreId.Value.ToString() : null,
                ComponenteCurricular = ra.Questao.Questionario.ComponenteCurricular.Nome,
                Proficiencia = ra.Questao.Questionario.Proficiencia.Nome,
                ModalidadeId = ra.Questao.Questionario.ModalidadeId ?? 0,
                CodigoEolEscola = ra.UeId,
                RacaId = ra.RacaCorId,
                GeneroId = ra.GeneroSexoId,
                CodigoDre = ra.DreId,
                TurmaId = ra.TurmaId,
                AnoTurma = ra.AnoTurma
            })
            .ToListAsync(cancellationToken);
    }

    private static IQueryable<RespostaAluno> AplicarFiltrosRelatorioConsolidado(IQueryable<RespostaAluno> query, FiltroConsolidadoDto filtro)
    {
        if (!AbrangenciaValida(filtro))
            return query.Where(_ => false);

        var turmasAbrangencia = filtro.TurmasAbrangencia;

        var filtros = new List<(bool Aplicar, System.Linq.Expressions.Expression<Func<RespostaAluno, bool>> Predicado)>
        {
            (filtro.AnoLetivo > 0,                                          ra => ra.AnoLetivo == filtro.AnoLetivo),
            FiltroDre(filtro),
            FiltroUe(filtro),
            (turmasAbrangencia != null && turmasAbrangencia.Count > 0,      ra => ra.TurmaId != null && turmasAbrangencia!.Contains(ra.TurmaId!)),
            (filtro.Modalidade > 0,                                         ra => ra.ModalidadeId == filtro.Modalidade),
            (filtro.BimestreId.HasValue,                                    ra => ra.BimestreId == filtro.BimestreId),
            FiltroBimestreEjaPorSemestre(filtro),
            (filtro.SemestreId > 0,                                         ra => ra.SemestreId == filtro.SemestreId),
            (filtro.ProficienciaId > 0,                                     ra => ra.Questao.Questionario.ProficienciaId == filtro.ProficienciaId),
            (filtro.ComponenteCurricularId > 0,                             ra => ra.Questao.Questionario.ComponenteCurricularId == filtro.ComponenteCurricularId),
            (filtro.GeneroId > 0,                                           ra => ra.GeneroSexo != null && ra.GeneroSexo.Id == filtro.GeneroId),
            (filtro.RacaId > 0,                                             ra => ra.RacaCor != null && ra.RacaCor.Id == filtro.RacaId),
            (filtro.AnoTurma != null && filtro.AnoTurma.Count != 0,         ra => ra.AnoTurma.HasValue && filtro.AnoTurma!.Contains(ra.AnoTurma.Value)),
            (filtro.Pap.HasValue,                                           ra => ra.Pap == filtro.Pap),
            (filtro.Aee.HasValue,                                           ra => ra.Aee == filtro.Aee),
            (filtro.Deficiente.HasValue,                                    ra => ra.Deficiente == filtro.Deficiente),
            (filtro.PossuiLinguaPortuguesaSegundaLingua.HasValue,           PredicadoLinguaPortuguesaSegundaLingua(filtro.PossuiLinguaPortuguesaSegundaLingua ?? false))
        };

        return filtros
            .Where(f => f.Aplicar)
            .Aggregate(query, (q, f) => q.Where(f.Predicado));
    }

    private static (bool Aplicar, System.Linq.Expressions.Expression<Func<RespostaAluno, bool>> Predicado) FiltroDre(FiltroConsolidadoDto filtro)
    {
        var dresAbrangencia = filtro.DresAbrangencia;
        var aplicar = !string.IsNullOrEmpty(filtro.Dre) || (dresAbrangencia != null && dresAbrangencia.Count > 0);
        return (aplicar, ra => filtro.Dre != null ? ra.DreId == filtro.Dre : dresAbrangencia!.Contains(ra.DreId!));
    }

    private static (bool Aplicar, System.Linq.Expressions.Expression<Func<RespostaAluno, bool>> Predicado) FiltroUe(FiltroConsolidadoDto filtro)
    {
        var uesAbrangencia = filtro.UesAbrangencia;
        var aplicar = !string.IsNullOrEmpty(filtro.Ue) || (uesAbrangencia != null && uesAbrangencia.Count > 0);
        return (aplicar, ra => filtro.Ue != null ? ra.UeId == filtro.Ue : uesAbrangencia!.Contains(ra.UeId!));
    }

    private static (bool Aplicar, System.Linq.Expressions.Expression<Func<RespostaAluno, bool>> Predicado) FiltroBimestreEjaPorSemestre(FiltroConsolidadoDto filtro)
    {
        var ehEjaSemBimestreInformado = filtro.Modalidade == (int)Modalidade.EJA && !filtro.BimestreId.HasValue;
        int[]? bimestresPermitidos = ehEjaSemBimestreInformado && filtro.SemestreId is 1 or 2
            ? BimestreModalidadeEjaStrategy.BimestresPermitidosParaSemestre(filtro.SemestreId)
            : null;

        return (bimestresPermitidos != null, ra => ra.BimestreId.HasValue && bimestresPermitidos!.Contains(ra.BimestreId.Value));
    }

    private static bool AbrangenciaValida(FiltroConsolidadoDto filtro)
    {
        if (filtro.AcessoIrrestrito)
            return true;

        if (string.IsNullOrEmpty(filtro.Dre) && (filtro.DresAbrangencia == null || filtro.DresAbrangencia.Count == 0))
            return false;

        if (!string.IsNullOrEmpty(filtro.Dre) && string.IsNullOrEmpty(filtro.Ue) && (filtro.UesAbrangencia == null || filtro.UesAbrangencia.Count == 0))
            return false;

        if (filtro.TurmasAbrangencia != null && filtro.TurmasAbrangencia.Count == 0)
            return false;

        return true;
    }

    private static System.Linq.Expressions.Expression<Func<RespostaAluno, bool>> PredicadoLinguaPortuguesaSegundaLingua(bool possuiLingua)
    {
        return ra => ra.Sondagem.Respostas.Any(ra2 =>
            ra2.AlunoId == ra.AlunoId &&
            ra2.Questao.Tipo == TipoQuestao.LinguaPortuguesaSegundaLingua &&
            ra2.OpcaoResposta != null &&
            ra2.OpcaoResposta.DescricaoOpcaoResposta != null &&
            string.Equals(ra2.OpcaoResposta.DescricaoOpcaoResposta, "sim", StringComparison.OrdinalIgnoreCase) &&
            !ra2.Excluido) == possuiLingua;
    }

    public async Task<IEnumerable<SME.Sondagem.Infrastructure.Dtos.Sondagem.RespostaAlunoLegadoDto>> ObterRespostasSemContextoPaginadoAsync(int respostaId, int pagina, int tamanhoLote, CancellationToken cancellationToken = default)
    {
        var offset = (pagina - 1) * tamanhoLote;
        var query = @"
            SELECT 
                r.id AS Id,
                r.aluno_id AS AlunoId,
                r.sondagem_id AS SondagemId,
                EXTRACT(YEAR FROM s.data_aplicacao) AS AnoLetivo
            FROM resposta_aluno r
            INNER JOIN sondagem s ON s.id = r.sondagem_id
            WHERE r.id > @respostaId AND r.turma_id IS NULL AND r.excluido = false and r.ano_turma IS NULL
            ORDER BY r.id
            LIMIT @TamanhoLote OFFSET @Offset";

        var conexao = _context.Database.GetDbConnection();
        return await conexao.QueryAsync<SME.Sondagem.Infrastructure.Dtos.Sondagem.RespostaAlunoLegadoDto>(query, new { respostaId, TamanhoLote = tamanhoLote, Offset = offset });
    }

    public async Task<int> AtualizarContextoLoteAsync(IEnumerable<SME.Sondagem.Infrastructure.Dtos.Sondagem.AtualizarContextoRespostaAlunoDto> lote, CancellationToken cancellationToken = default)
    {
        if (!lote.Any()) return 0;

        var query = @"
            UPDATE resposta_aluno
            SET 
                turma_id = @TurmaId,
                modalidade_id = @ModalidadeId,
                ue_id = @UeId,
                dre_id = @DreId,
                ano_letivo = @AnoLetivo,
                ano_turma = @AnoTurma,
                raca_cor_id = @RacaCorId,
                genero_sexo_id = @GeneroSexoId,
                pap = @Pap,
                aee = @Aee,
                deficiente = @Deficiente
            WHERE id = @Id";

        var conexao = _context.Database.GetDbConnection();
        return await conexao.ExecuteAsync(query, lote);
    }
}

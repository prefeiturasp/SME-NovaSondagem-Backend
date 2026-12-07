using SME.Sondagem.Aplicacao.Agregadores;
using SME.Sondagem.Aplicacao.Interfaces.Base;
using SME.Sondagem.Aplicacao.Interfaces.Services;
using SME.Sondagem.Aplicacao.Services.EOL;
using SME.Sondagem.Dominio;
using SME.Sondagem.Dominio.Constantes.MensagensNegocio;
using SME.Sondagem.Dominio.Entidades.Sondagem;
using SME.Sondagem.Dominio.Enums;
using SME.Sondagem.Dominio.Strategies.Bimestre;
using SME.Sondagem.Infra.Dtos.Questionario;
using SME.Sondagem.Infrastructure.Dtos.Questionario;
using SME.Sondagem.Infrastructure.Dtos.Questionario.Relatorio;
using SME.Sondagem.Infrastructure.Interfaces;

namespace SME.Sondagem.Aplicacao.UseCases.Questionario.Base;

public abstract class QuestionarioSondagemUseCaseBase : IQuestionarioSondagemUseCaseBase
{
    /// <summary>
    /// Proficiência 9 (Escrita EJA, questionário 17) e 10 (Leitura EJA, questionário 13) — únicos
    /// questionários EJA com exatamente 2 bimestres por semestre (confirmado em `questionario_bimestre`
    /// de produção: só eles têm somente bimestre_id 2/3 vinculados, sem 4/5). Outros questionários EJA
    /// (ex: proficiência 6, "Capacidade Leitora EJA") já têm os 4 bimestres vinculados de propósito e
    /// não devem ser filtrados por semestre aqui.
    /// </summary>
    private static readonly int[] ProficienciasComBimestrePorSemestreEja = [9, 10];

    protected readonly RepositoriosElastic _repositoriosElastic;
    protected readonly RepositoriosSondagem _repositoriosSondagem;
    protected readonly IAlunoPapService _alunoPapService;
    protected readonly IAlunoAeeService _alunoAeeService;
    protected readonly IControleAcessoService _controleAcessoService;
    protected readonly IServicoUsuario _servicoUsuario;
    protected readonly IDadosAlunosService _dadosAlunosService;

    protected QuestionarioSondagemUseCaseBase(
        RepositoriosElastic repositoriosElastic,
        RepositoriosSondagem repositoriosSondagem,
        IAlunoPapService alunoPapService,
        IAlunoAeeService alunoAeeService,
        IControleAcessoService controleAcessoService,
        IServicoUsuario servicoUsuario,
        IDadosAlunosService dadosAlunosService
        )
    {
        _repositoriosElastic = repositoriosElastic ?? throw new ArgumentNullException(nameof(repositoriosElastic));
        _repositoriosSondagem = repositoriosSondagem ?? throw new ArgumentNullException(nameof(repositoriosSondagem));
        _alunoPapService = alunoPapService ?? throw new ArgumentNullException(nameof(alunoPapService));
        _alunoAeeService = alunoAeeService ?? throw new ArgumentNullException(nameof(alunoAeeService));
        _controleAcessoService = controleAcessoService ?? throw new ArgumentNullException(nameof(controleAcessoService));
        _servicoUsuario = servicoUsuario ?? throw new ArgumentNullException(nameof(servicoUsuario));
        _dadosAlunosService = dadosAlunosService ?? throw new ArgumentNullException(nameof(dadosAlunosService));
    }

    public async Task<object> ExecutarProcessamentoQuestionario(FiltroQuestionario filtro, bool ehRelatorio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var exibirBimestreNaDescricaoColuna = await ExibirBimestreNaDescricaoColuna(filtro);
        var turma = await ValidarFiltroEModalidade(filtro, cancellationToken);
        await ValidarAcessoTurmaAsync(turma, cancellationToken);
        var sondagemAtiva = await ObterSondagemAtiva(cancellationToken);

        return await ProcessarQuestionario(filtro, turma, sondagemAtiva, ehRelatorio, exibirBimestreNaDescricaoColuna, cancellationToken);
    }
    
    protected virtual Task ValidarAcessoTurmaAsync(TurmaElasticDto turma, CancellationToken cancellationToken)
        => Task.CompletedTask;

    private async Task<bool> ExibirBimestreNaDescricaoColuna(FiltroQuestionario filtro)
    {
        var ehTodosBimestreOuInicial = EhBimestreTodos(filtro.BimestreId);
        var ehMatematicaOuLinguaPortuguesa = await EhMatematicaOuLinguaPortuguesa(filtro.ComponenteCurricularId);
        var ehProficienciaLeitura = await EhProficienciaLeituraMapSaberes(filtro.ProficienciaId);
        return ehTodosBimestreOuInicial && ehMatematicaOuLinguaPortuguesa && ehProficienciaLeitura;
    }

    protected async Task<TurmaElasticDto> ValidarFiltroEModalidade(FiltroQuestionario filtro, CancellationToken cancellationToken)
    {
        var turma = await _repositoriosElastic.RepositorioElasticTurma.ObterTurmaPorId(filtro, cancellationToken)
            ?? throw new RegraNegocioException(MensagemNegocioComuns.TURMA_NAO_LOCALIZADA, 400);

        if (filtro.ProficienciaId == 0)
            throw new RegraNegocioException(MensagemNegocioComuns.PROFICIENCIA_OBRIGATORIA_NO_FILTRO, 400);

        return turma;
    }

    protected async Task<Dominio.Entidades.Sondagem.Sondagem> ObterSondagemAtiva(CancellationToken cancellationToken)
    {
        return await _repositoriosSondagem.RepositorioSondagem.ObterSondagemAtiva(cancellationToken)
            ?? throw new RegraNegocioException(MensagemNegocioComuns.SONDAGEM_ATIVA_NAO_CADASTRADA);
    }

    private static DateTime ObterDataInicioSondagem(Dominio.Entidades.Sondagem.Sondagem sondagemAtiva)
    {
        var hoje = DateTime.Now.Date;
        return sondagemAtiva.PeriodosBimestre.FirstOrDefault(p => hoje >= p.DataInicio.Date && hoje <= p.DataFim.Date)?.DataInicio ?? DateTime.MinValue;
    }

    private async Task<object> ProcessarQuestionario(
        FiltroQuestionario filtro,
        TurmaElasticDto turma,
        Dominio.Entidades.Sondagem.Sondagem sondagemAtiva,
        bool ehRelatorio, bool exibirBimestreNaDescricaoColuna,
        CancellationToken cancellationToken)
    {
        var contextoProcessamento = await ConstruirContextoProcessamento(filtro, turma, sondagemAtiva, ehRelatorio, cancellationToken);

        var dadosAlunos = await ObterDadosAlunos(filtro.TurmaId, turma.CodigoTurma, turma.CodigoEscola, turma.AnoLetivo, contextoProcessamento, cancellationToken);

        var linguaPortuguesaSegundaLingua = contextoProcessamento.QuestaoLinguaPortuguesa;

        var periodoInicioSondagem = ObterDataInicioSondagem(sondagemAtiva);

        var respostasProcessadas = ProcessarRespostas(
            contextoProcessamento.RespostasAlunosPorQuestoes,
            linguaPortuguesaSegundaLingua!,
            contextoProcessamento.Alunos,
            periodoInicioSondagem
        );

        var estudantes = await ConstruirEstudantes(dadosAlunos, sondagemAtiva, contextoProcessamento, respostasProcessadas, ehRelatorio, exibirBimestreNaDescricaoColuna, filtro);

        var legenda = ConstruirLegenda(contextoProcessamento);

        var questaoId = contextoProcessamento.QuestoesAtivas.FirstOrDefault(x => x.Tipo != TipoQuestao.LinguaPortuguesaSegundaLingua)?.Id ?? 0;

        var tituloTabelaRespostas = ObterTituloTabelaRespostas(contextoProcessamento.QuestoesAtivas);
        if (ehRelatorio)
        {
            return new QuestionarioSondagemRelatorioDto
            {
                TituloTabelaRespostas = tituloTabelaRespostas,
                Semestre = turma.Semestre.ToString() + "º semestre",
                Estudantes = [.. estudantes.OrderBy(e => e.Nome)],
                Legenda = legenda,
                QuestionarioId = contextoProcessamento.QuestionarioId
            };
        }

        return new QuestionarioSondagemDto
        {
            QuestaoId = questaoId,
            SondagemId = sondagemAtiva.Id,
            TituloTabelaRespostas = tituloTabelaRespostas,
            PodeSalvar = await _controleAcessoService.ValidarPermissaoAcessoAsync(turma.CodigoTurma.ToString(), turma.CodigoEscola, turma.AnoTurma, cancellationToken),
            Estudantes = [.. estudantes.OrderBy(e => e.Nome)],
            InseridoPor = respostasProcessadas.InseridoPor,
            AlteradoPor = respostasProcessadas.AlteradoPor,
            QuestionarioId = contextoProcessamento.QuestionarioId
        };
    }

    private async Task<ContextoProcessamentoDto> ConstruirContextoProcessamento(
        FiltroQuestionario filtro,
        TurmaElasticDto turma,
        Dominio.Entidades.Sondagem.Sondagem sondagemAtiva,
        bool ehRelatorio,
        CancellationToken cancellationToken)
    {
        var modalidade = turma.Modalidade;
        int ano = int.TryParse(turma.AnoTurma, out int anoTurma) ? anoTurma : filtro.Ano;
        int anoLetivo = filtro.AnoLetivo != 0 ? filtro.AnoLetivo : turma.AnoLetivo;

        ValidarModalidadeEAno(modalidade, ano);

        var questoesAtivas = await ObterQuestoesAtivas(modalidade, ano, anoLetivo, filtro.ProficienciaId, cancellationToken);

        var questaoLinguaPortuguesa = questoesAtivas.FirstOrDefault(x => x.Tipo == TipoQuestao.LinguaPortuguesaSegundaLingua);
        var questoesIds = ObterQuestoesIdsPorTipo(questoesAtivas);

        var bimestresForaDoPadrao = await _repositoriosSondagem.RepositorioBimestre
            .ObterBimestresPorQuestionarioIdAsync(ObterIdQuestionario(questoesAtivas), cancellationToken);

        var periodosBimestre = bimestresForaDoPadrao?.Count > 0 ? bimestresForaDoPadrao : sondagemAtiva.PeriodosBimestre;

        var ehEjaComBimestrePorSemestre = modalidade == (int)Modalidade.EJA && ProficienciasComBimestrePorSemestreEja.Contains(filtro.ProficienciaId);
        var ehSegundoSemestreEja = false;

        if (ehEjaComBimestrePorSemestre)
        {
            if (filtro.SemestreId is not 1 and not 2)
                throw new RegraNegocioException(MensagemNegocioComuns.SEMESTRE_OBRIGATORIO_EJA, 400);

            ehSegundoSemestreEja = filtro.SemestreId == 2;
            var bimestresPermitidos = BimestreModalidadeEjaStrategy.BimestresPermitidosParaSemestre(filtro.SemestreId);
            periodosBimestre = [.. periodosBimestre.Where(p => bimestresPermitidos.Contains(p.BimestreId))];
        }

        var colunas = ObterColunas(
            ehRelatorio && filtro.BimestreId.HasValue
                ? periodosBimestre.Where(p => p.BimestreId == filtro.BimestreId.Value).ToList()
                : periodosBimestre,
            questoesAtivas,
            filtro.BimestreId
        );

        if (ehSegundoSemestreEja)
        {
            foreach (var coluna in colunas)
                coluna.DescricaoColuna = BimestreModalidadeEjaStrategy.RenomearSegundoSemestre(coluna.IdCiclo, coluna.DescricaoColuna);
        }

        var alunos = await ObterAlunos(filtro.TurmaId, anoLetivo, cancellationToken);

        var codigosAlunos = alunos.Select(a => a.CodigoAluno).ToList();

        var respostasAlunosPorQuestoes = await _repositoriosSondagem.RepositorioRespostaAluno.ObterRespostasAlunosPorQuestoesAsync(
            [.. codigosAlunos.Select(x => (long)x)],
            [.. questoesIds.Select(x => (long)x)],
            sondagemAtiva.Id,
            turma.CodigoTurma.ToString(),
            cancellationToken);

        var questaoIdPrincipal = questoesAtivas.First(x => x.Tipo != TipoQuestao.LinguaPortuguesaSegundaLingua).Id;

        return new ContextoProcessamentoDto
        {
            QuestoesAtivas = questoesAtivas,
            QuestaoLinguaPortuguesa = questaoLinguaPortuguesa,
            Colunas = colunas,
            Alunos = alunos,
            CodigosAlunos = codigosAlunos,
            RespostasAlunosPorQuestoes = respostasAlunosPorQuestoes.ToDictionary(
                x => (x.Key.CodigoAluno, x.Key.BimestreId, x.Key.QuestaoId),
                x => x.Value
            ),
            QuestaoIdPrincipal = questaoIdPrincipal,
            QuestionarioId = questoesAtivas.FirstOrDefault()?.QuestionarioId
        };
    }

    private async Task<List<EstudanteQuestionarioDto>> ConstruirEstudantes(
            DadosAlunosDto dadosAlunos,
            Dominio.Entidades.Sondagem.Sondagem sondagemAtiva,
            ContextoProcessamentoDto contexto,
            RespostasProcessadasDto respostasProcessadas,
            bool ehRelatorio,
            bool exibirBimestreNaDescricaoColuna,
            FiltroQuestionario filtro)
    {
        var descricoesBimestre = new Dictionary<int, string>();
        if (exibirBimestreNaDescricaoColuna)
        {
            var bimestreIds = contexto.Colunas
                .Where(c => c.IdCiclo != 0)
                .Select(c => c.IdCiclo)
                .Distinct();

            foreach (var id in bimestreIds)
            {
                var bimestre = await _repositoriosSondagem.RepositorioBimestre.ObterPorIdAsync(id);
                descricoesBimestre[id] = bimestre?.Descricao ?? string.Empty;
            }
        }

        var contextoColunaDto = new ContextoColunaDto(
            sondagemAtiva,
            contexto.QuestaoIdPrincipal,
            exibirBimestreNaDescricaoColuna,
            respostasProcessadas.RespostasConvertidas,
            descricoesBimestre,
            ehRelatorio
        );

        var estudantes = new List<EstudanteQuestionarioDto>();

        var periodoInicioSondagem = ObterDataInicioSondagem(sondagemAtiva);

        if (periodoInicioSondagem.Date == DateTime.MinValue.Date)
        {
            periodoInicioSondagem = sondagemAtiva.PeriodosBimestre.OrderBy(p => p.DataInicio).FirstOrDefault()?.DataInicio ?? DateTime.MinValue;
        }

        var alunosComResposta = contexto.RespostasAlunosPorQuestoes.Values
           .Select(r => r.AlunoId)
           .ToHashSet();

        foreach (var aluno in contexto.Alunos)
        {
            if (!DeveConsiderarAlunoNaSondagem(aluno, periodoInicioSondagem, alunosComResposta))
                continue;

            var colunasAluno = contexto.Colunas
                .Select(c => ConstruirColunaAluno(c, aluno, contextoColunaDto, filtro))
                .ToList();

            var estudante = ConstruirEstudante(aluno, dadosAlunos, [.. colunasAluno.OrderBy(x => x.BimestreId)], periodoInicioSondagem);

            estudantes.Add(estudante);
        }

        return estudantes;
    }

    private static bool DeveConsiderarAlunoNaSondagem(
        AlunoElasticDto aluno,
        DateTime periodoInicioSondagem,
        HashSet<int> alunosComResposta)
    {
        if (alunosComResposta.Contains(aluno.CodigoAluno))
            return true;

        if (aluno.CodigoSituacaoMatricula == (int)SituacaoMatriculaAluno.RemanejadoSaida)
            return aluno.DataSituacao.Date >= periodoInicioSondagem.Date;

        return aluno.CodigoSituacaoMatricula.EhCursandoTurma();
    }

    private static List<LegendaQuestionarioDto> ConstruirLegenda(ContextoProcessamentoDto contexto)
    {
        var descricoesExcluidas = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sim", "Não", "Nao", "Sem preenchimento"
        };

        var todasOpcoesResposta = contexto.QuestoesAtivas
            .Where(q => q.Tipo != TipoQuestao.LinguaPortuguesaSegundaLingua)
            .SelectMany(q => q.QuestaoOpcoes)
            .Where(qo => !descricoesExcluidas.Contains(qo.OpcaoResposta.DescricaoOpcaoResposta?.Trim() ?? ""))
            .Select(qo => qo.OpcaoResposta)
            .DistinctBy(or => or.Id)
            .OrderBy(l => l.Ordem)
            .ThenBy(l => l.Id)
            .ToList();

        return todasOpcoesResposta
            .Select(opcao => new LegendaQuestionarioDto
            {
                Id = opcao.Id,
                Ordem = opcao.Ordem,
                DescricaoOpcaoResposta = opcao.DescricaoOpcaoResposta,
                Legenda = opcao.Legenda,
                CorFundo = opcao.CorFundo,
                CorTexto = opcao.CorTexto
            }).ToList();
    }

    protected virtual EstudanteQuestionarioDto ConstruirEstudante(
        AlunoElasticDto aluno,
        DadosAlunosDto dadosAlunos,
        List<ColunaQuestionarioDto> colunasAluno,
        DateTime periodoInicioSondagem)
    {
        var nomeExibicao = !string.IsNullOrWhiteSpace(aluno.NomeSocialAluno)
            ? aluno.NomeSocialAluno
            : aluno.NomeAluno ?? string.Empty;

        var estudante = new EstudanteQuestionarioDto
        {
            NumeroAlunoChamada = aluno.NumeroAlunoChamada,
            Codigo = aluno.CodigoAluno,
            Nome = nomeExibicao,
            NomeRelatorio = nomeExibicao + " (" + aluno.CodigoAluno + ")",
            LinguaPortuguesaSegundaLingua = dadosAlunos.AlunosComLinguaPortuguesaSegundaLingua.TryGetValue(aluno.CodigoAluno, out var lingua) && lingua,
            Pap = dadosAlunos.AlunosComPap.TryGetValue(aluno.CodigoAluno, out var pap) && pap,
            Aee = dadosAlunos.AlunosComAee.TryGetValue(aluno.CodigoAluno, out var aee) && aee,
            PossuiDeficiencia = aluno.PossuiDeficiencia == 1,
            DataSituacao = aluno.DataSituacao,
            Coluna = colunasAluno,
            EstudanteRemanejado = aluno.DataSituacao.Date >= periodoInicioSondagem.Date && aluno.CodigoSituacaoMatricula == (int)SituacaoMatriculaAluno.RemanejadoSaida ? new EstudanteRemanejadoDto { Data = aluno.DataSituacao } : null
        };

        if (dadosAlunos.DadosRacaGenero?.TryGetValue((long)aluno.CodigoAluno, out var dados) == true)
        {
            estudante.Raca = dados.Raca;
            estudante.Genero = dados.Sexo;
        }

        return estudante;
    }

    protected static void ValidarModalidadeEAno(int modalidade, int ano)
    {
        if (modalidade != (int)Modalidade.Fundamental && modalidade != (int)Modalidade.EJA)
            throw new ErroNaoEncontradoException(MensagemNegocioComuns.MODALIDADE_SEM_QUESTIONARIO);

        if (ano is < 1 or > 3)
            throw new ErroNaoEncontradoException(MensagemNegocioComuns.SERIE_SEM_QUESTIONARIO);
    }

    protected async Task<IEnumerable<Dominio.Entidades.Questionario.Questao>> ObterQuestoesAtivas(
        int modalidade,
        int ano,
        int anoLetivo,
        int proficienciaId,
        CancellationToken cancellationToken)
    {
        var questoesAtivas = await _repositoriosSondagem.RepositorioQuestao.ObterQuestoesAtivasPorFiltroAsync(
            modalidade,
            anoLetivo,
            proficienciaId,
            ano,
            cancellationToken);

        return questoesAtivas?.Any() == true
            ? questoesAtivas
            : throw new ErroNaoEncontradoException(MensagemNegocioComuns.QUESTOES_ATIVAS_NAO_ENCONTRADAS);
    }

    protected static List<int> ObterQuestoesIdsPorTipo(IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        return [.. questoesAtivas.Select(q => q.Id)];
    }

    protected static int ObterIdQuestionario(IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        return questoesAtivas.FirstOrDefault()?.QuestionarioId ?? 0;
    }

    protected async Task<IEnumerable<AlunoElasticDto>> ObterAlunos(int turmaId, int anoLetivo, CancellationToken cancellationToken)
    {
        var alunos = await _repositoriosElastic.RepositorioElasticAluno.ObterAlunosPorIdTurma(turmaId, anoLetivo, cancellationToken);

        return alunos?.Any() == true
            ? alunos
            : throw new ErroNaoEncontradoException(MensagemNegocioComuns.ALUNOS_NAO_CADASTRADOS_TURMA);
    }

    protected static List<ColunaQuestionarioDto> ObterColunas(
        ICollection<SondagemPeriodoBimestre> periodosBimestre,
        IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas,
        int? bimestreId)
    {
        var possuiSubperguntas = PossuiQuestaoVinculo(questoesAtivas);

        if (possuiSubperguntas)
        {
            return bimestreId.HasValue
                ? ObterColunasPorSubperguntas(periodosBimestre, questoesAtivas, bimestreId.Value)
                : ObterColunasPorSubperguntasParaTodosBimestres(periodosBimestre, questoesAtivas);
        }

        return ObterColunasPorBimestres(periodosBimestre, questoesAtivas);
    }

    private static List<ColunaQuestionarioDto> ObterColunasPorSubperguntasParaTodosBimestres(
        ICollection<SondagemPeriodoBimestre> periodosBimestre,
        IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        var agora = DateTime.Now;

        var colunas = periodosBimestre
            .Where(p => !p.Excluido)
            .OrderBy(p => p.DataInicio)
            .SelectMany(p =>
            {
                var periodoAtivo = agora >= p.DataInicio && agora <= p.DataFim;

                return questoesAtivas
                    .Where(q => !q.Excluido && q.Tipo != TipoQuestao.QuestaoComSubpergunta)
                    .OrderBy(q => q.Ordem)
                    .Select(q => new ColunaQuestionarioDto
                    {
                        IdCiclo = p.BimestreId,
                        DescricaoColuna = q.Nome,
                        PeriodoBimestreAtivo = periodoAtivo,
                        QuestaoSubrespostaId = q.Id,
                        OpcaoResposta = ObterOpcoesRespostasPorQuestao(q.Id, questoesAtivas)
                    });
            })
            .ToList();

        return colunas.Count != 0
            ? colunas
            : throw new ErroNaoEncontradoException(MensagemNegocioComuns.COLUNAS_SUBPERGUNTAS_NAO_OBTIDAS);
    }

    private static List<ColunaQuestionarioDto> ObterColunasPorSubperguntas(
        ICollection<SondagemPeriodoBimestre> periodosBimestre,
        IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas,
        int bimestreId)
    {
        var periodo = periodosBimestre
            .FirstOrDefault(p => !p.Excluido && p.BimestreId == bimestreId)
            ?? throw new ErroNaoEncontradoException(MensagemNegocioComuns.PERIODO_BIMESTRE_NAO_ENCONTRADO);

        var agora = DateTime.Now;
        var periodoAtivo = agora >= periodo.DataInicio && agora <= periodo.DataFim;

        var colunasPorQuestao = questoesAtivas
            .Where(q => !q.Excluido && q.Tipo != TipoQuestao.QuestaoComSubpergunta)
            .OrderBy(q => q.Ordem)
            .Select(q => new ColunaQuestionarioDto
            {
                IdCiclo = bimestreId,
                DescricaoColuna = q.Nome,
                PeriodoBimestreAtivo = periodoAtivo,
                QuestaoSubrespostaId = q.Id,
                OpcaoResposta = ObterOpcoesRespostasPorQuestao(q.Id, questoesAtivas)
            })
            .ToList();

        return colunasPorQuestao.Count != 0
            ? colunasPorQuestao
            : throw new ErroNaoEncontradoException(MensagemNegocioComuns.COLUNAS_SUBPERGUNTAS_NAO_OBTIDAS);
    }

    private static List<ColunaQuestionarioDto> ObterColunasPorBimestres(ICollection<SondagemPeriodoBimestre> periodosBimestre, IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        var questaoBimestre = questoesAtivas.FirstOrDefault(q => q.Tipo != TipoQuestao.LinguaPortuguesaSegundaLingua)
            ?? throw new ErroNaoEncontradoException(MensagemNegocioComuns.QUESTAO_PRINCIPAL_NAO_ENCONTRADA);

        var opcoesResposta = ObterOpcoesRespostasPorQuestao(questaoBimestre.Id, questoesAtivas);

        var bimestresAtivos = periodosBimestre
            .Where(p => !p.Excluido)
            .Select(p => new ColunaQuestionarioDto
            {
                IdCiclo = p.BimestreId,
                DescricaoColuna = p.Bimestre?.Descricao ?? string.Empty,
                PeriodoBimestreAtivo = DateTime.Now >= p.DataInicio && DateTime.Now <= p.DataFim,
                OpcaoResposta = opcoesResposta
            })
            .ToList();

        return bimestresAtivos.Count != 0
            ? bimestresAtivos
            : throw new ErroNaoEncontradoException(MensagemNegocioComuns.COLUNAS_CICLOS_NAO_OBTIDAS);
    }

    protected static List<OpcaoRespostaDto> ObterOpcoesRespostasPorQuestao(int questaoId, IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        return questoesAtivas
            .Where(q => q.Id == questaoId)
            .SelectMany(q => q.QuestaoOpcoes)
            .OrderBy(qo => qo.Ordem)
            .Select(qo => new OpcaoRespostaDto
            {
                Ordem = qo.Ordem,
                DescricaoOpcaoResposta = qo.OpcaoResposta.DescricaoOpcaoResposta,
                Legenda = qo.OpcaoResposta.Legenda,
                CorFundo = qo.OpcaoResposta.CorFundo,
                CorTexto = qo.OpcaoResposta.CorTexto,
                Id = qo.OpcaoResposta.Id
            })
            .ToList();
    }

    protected static bool PossuiQuestaoVinculo(IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        return questoesAtivas.Any(q => q.QuestaoVinculo?.Tipo == TipoQuestao.QuestaoComSubpergunta);
    }

    protected static RespostasProcessadasDto ProcessarRespostas(
        Dictionary<(long CodigoAluno, int? BimestreId, long QuestaoId), RespostaAluno> respostasAlunosPorQuestoes,
        Dominio.Entidades.Questionario.Questao linguaPortuguesaSegundaLingua,
        IEnumerable<AlunoElasticDto> alunosAtivos,
        DateTime dataInicioSondagem)
    {
        var alunosComResposta = respostasAlunosPorQuestoes.Values
            .Select(r => r.AlunoId)
            .ToHashSet();

        var codigosAlunosConsiderados = alunosAtivos
            .Where(a => DeveConsiderarAlunoNaSondagem(a, dataInicioSondagem, alunosComResposta))
            .Select(a => a.CodigoAluno)
            .ToHashSet();

        var respostasAuditoria = respostasAlunosPorQuestoes.Values
            .Where(r => codigosAlunosConsiderados.Contains(r.AlunoId))
            .ToList();

        if (linguaPortuguesaSegundaLingua != null)
            respostasAuditoria = [.. respostasAuditoria.Where(x => x.QuestaoId != linguaPortuguesaSegundaLingua.Id)];

        var (Insercao, Alteracao) = ObterAuditoria(respostasAuditoria);

        var respostasConvertidas = respostasAlunosPorQuestoes
            .Where(x => x.Value?.OpcaoRespostaId is not null && codigosAlunosConsiderados.Contains((int)x.Key.CodigoAluno))
            .GroupBy(x => (
                CodigoAluno: (int)x.Key.CodigoAluno,
                x.Key.BimestreId,
                x.Key.QuestaoId
            ))
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.Value!).First()
            );

        return new RespostasProcessadasDto
        {
            InseridoPor = Insercao,
            AlteradoPor = Alteracao,
            RespostasConvertidas = respostasConvertidas
        };
    }

    private static (string? Insercao, string? Alteracao) ObterAuditoria(List<RespostaAluno> respostaAlunos)
    {
        var criadoMaisAntigo = respostaAlunos
           .OrderBy(r => r.CriadoEm)
           .FirstOrDefault();

        var alteradoMaisRecente = respostaAlunos
            .Where(r => r.AlteradoEm.HasValue)
            .OrderByDescending(r => r.AlteradoEm)
            .FirstOrDefault();

        var nomeInseridoPor = criadoMaisAntigo is not null
            ? $"Inserido por {criadoMaisAntigo.CriadoPor} ({criadoMaisAntigo.CriadoRF}) em {criadoMaisAntigo.CriadoEm:dd/MM/yyyy HH:mm}"
            : null;

        var nomeAlteradoPor = alteradoMaisRecente is not null
            ? $"Alterado por {alteradoMaisRecente.AlteradoPor} ({alteradoMaisRecente.AlteradoRF}) em {alteradoMaisRecente.AlteradoEm:dd/MM/yyyy HH:mm}"
            : null;

        return (nomeInseridoPor, nomeAlteradoPor);
    }

    protected static ColunaQuestionarioDto ConstruirColunaAluno(ColunaQuestionarioDto colunaBase, AlunoElasticDto aluno, ContextoColunaDto contexto, FiltroQuestionario filtro)
    {
        long questaoIdChave = colunaBase.QuestaoSubrespostaId ?? (int)contexto.QuestaoIdPrincipal;
        int? bimestreIdChave = colunaBase.IdCiclo == 0 ? null : colunaBase.IdCiclo;

        int codigoAluno = aluno.CodigoAluno;
        int situacaoMatricula = aluno.CodigoSituacaoMatricula;
        DateTime dataSituacaoMatricula = aluno.DataSituacao;

        var chave = (CodigoAluno: codigoAluno, BimestreId: bimestreIdChave, QuestaoId: questaoIdChave);
        var possuiResposta = contexto.RespostasAlunosPorQuestoes.TryGetValue(chave, out var resposta);

        if (possuiResposta && resposta is not null &&
            colunaBase.OpcaoResposta?.Any(op => op.Id == resposta.OpcaoRespostaId && EhOpcaoSemPreenchimento(op)) == true)
        {
            possuiResposta = false;
            resposta = null;
        }

        var alunoAtivo = situacaoMatricula.EhCursandoTurma();

        var bimestrePeriodo = bimestreIdChave.HasValue
            ? contexto.SondagemAtiva.PeriodosBimestre.FirstOrDefault(p => p.BimestreId == bimestreIdChave)
            : null;

        var alunoEstavaNoBimestre = bimestrePeriodo == null
            || dataSituacaoMatricula.Date <= bimestrePeriodo.DataFim.Date;

        string? descricaoBimestre = string.Empty;
        if (contexto.ExibirBimestreNaDescricaoColuna && bimestreIdChave.HasValue)
            contexto.DescricoesBimestre.TryGetValue(bimestreIdChave.Value, out descricaoBimestre);

        var ehEja = filtro.Modalidade == (int)Modalidade.EJA;

        var retorno = new ColunaQuestionarioDto
        {
            IdCiclo = colunaBase.IdCiclo,
            BimestreId = bimestreIdChave,
            DescricaoColuna = contexto.ExibirBimestreNaDescricaoColuna && !ehEja
                ? $"{colunaBase.DescricaoColuna} - {descricaoBimestre}"
                : colunaBase.DescricaoColuna,
            PeriodoBimestreAtivo = alunoAtivo && alunoEstavaNoBimestre && colunaBase.PeriodoBimestreAtivo,
            QuestaoSubrespostaId = colunaBase.QuestaoSubrespostaId,
            OpcaoResposta = contexto.EhRelatorio
                ? colunaBase.OpcaoResposta?.Where(op => op.Id == resposta?.OpcaoRespostaId && !EhOpcaoSemPreenchimento(op))
                : colunaBase.OpcaoResposta?.Where(op => !EhOpcaoSemPreenchimento(op)),
            Resposta = ConstruirResposta(possuiResposta, resposta)
        };

        return retorno;
    }

    private static bool EhOpcaoSemPreenchimento(OpcaoRespostaDto op) =>
        string.Equals(op.DescricaoOpcaoResposta, "Sem preenchimento", StringComparison.OrdinalIgnoreCase);

    protected static RespostaDto ConstruirResposta(bool possuiResposta, RespostaAluno? resposta)
    {
        if (!possuiResposta || resposta is null)
            return new RespostaDto();

        var opcaoRespostaId = resposta.OpcaoRespostaId == 0 ? null : resposta.OpcaoRespostaId;

        return new RespostaDto
        {
            Id = resposta.Id,
            OpcaoRespostaId = opcaoRespostaId
        };
    }

    protected static string ObterTituloTabelaRespostas(IEnumerable<Dominio.Entidades.Questionario.Questao> questoesAtivas)
    {
        var primeiraQuestao = questoesAtivas.FirstOrDefault();

        return PossuiQuestaoVinculo(questoesAtivas)
            ? questoesAtivas.FirstOrDefault(q => q.QuestaoVinculo?.Tipo == TipoQuestao.QuestaoComSubpergunta)?.QuestaoVinculo?.Nome!
            : primeiraQuestao?.Nome ?? string.Empty;
    }

    protected virtual async Task<DadosAlunosDto> ObterDadosAlunos(
        int turmaId,
        int codigoTurma,
        string codigoUe,
        int anoLetivo,
        ContextoProcessamentoDto contexto,
        CancellationToken cancellationToken)
    {
        var alunosComPap = await _alunoPapService.VerificarAlunosPossuemProgramaPapAsync(
            contexto.CodigosAlunos,
            anoLetivo,
            cancellationToken) ?? new Dictionary<int, bool>();

        var alunosComAee = await _alunoAeeService.VerificarAlunosPossuemPlanoAeeAsync(
            contexto.CodigosAlunos,
            codigoTurma,
            codigoUe,
            cancellationToken) ?? new Dictionary<int, bool>();

        var alunosComLinguaPortuguesaSegundaLingua = await _repositoriosSondagem.RepositorioRespostaAluno
            .VerificarAlunosPossuiLinguaPortuguesaAsync(
                contexto.CodigosAlunos,
                contexto.QuestaoLinguaPortuguesa,
                codigoTurma.ToString(),
                cancellationToken);

        var dadosRacaGenero = await ObterDadosRacaGeneroAlunos(turmaId, contexto, cancellationToken);

        return new DadosAlunosDto
        {
            AlunosComPap = alunosComPap,
            AlunosComAee = alunosComAee,
            AlunosComLinguaPortuguesaSegundaLingua = alunosComLinguaPortuguesaSegundaLingua,
            DadosRacaGenero = dadosRacaGenero
        };
    }

    private async Task<Dictionary<long, (string Raca, string Sexo)>> ObterDadosRacaGeneroAlunos(int turmaId, ContextoProcessamentoDto contexto, CancellationToken cancellationToken)
    {
        var dadosAlunos = (await _dadosAlunosService.ObterDadosRacaGeneroAlunos(turmaId,cancellationToken)).ToList();

        var codigosNaLista = dadosAlunos.Select(aluno => aluno.CodigoAluno).ToHashSet();
        var alunosForaDaLista = contexto.CodigosAlunos.Where(codigo => !codigosNaLista.Contains(codigo)).ToList();

        if (alunosForaDaLista.Count > 0)
            dadosAlunos.AddRange(await _dadosAlunosService.ObterDadosRacaGeneroAlunosForaDaListaTurma(
                alunosForaDaLista,
                contexto.RespostasAlunosPorQuestoes.Values,
                cancellationToken));

        return dadosAlunos.ToDictionary(
            aluno => aluno.CodigoAluno,
            aluno => (aluno.Raca, aluno.Sexo)
        );
    }
        

    private static bool EhBimestreTodos(int? bimestreId)
    {
        return bimestreId == null;
    }

    private async Task<bool> EhMatematicaOuLinguaPortuguesa(int componenteCurricularId)
    {
        var componentes = new List<string> { "LÍNGUA PORTUGUESA", "MATEMÁTICA" };
        var componente = await _repositoriosSondagem.RepositorioComponenteCurricular.ObterPorIdAsync(componenteCurricularId);
        return componente != null && componentes.Contains(componente.Nome.ToUpper());
    }

    private async Task<bool> EhProficienciaLeituraMapSaberes(int proficienciaId)
    {
        var proficienciaLeitura = new List<string> { "LEITURA", "MAPEAMENTO DOS SABERES" };
        var proficiencia = await _repositoriosSondagem.RepositorioProficiencia.ObterPorIdAsync(proficienciaId);
        return proficiencia != null && proficienciaLeitura.Contains(proficiencia.Nome.ToUpper());
    }
}

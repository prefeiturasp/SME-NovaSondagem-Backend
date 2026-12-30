using Microsoft.EntityFrameworkCore;
using Moq;
using SME.Sondagem.Dados.Contexto;
using SME.Sondagem.Dados.Interfaces.Auditoria;
using SME.Sondagem.Dados.Repositorio.Postgres;
using SME.Sondagem.Dominio.Entidades;
using SME.Sondagem.Dominio.Entidades.Questionario;
using SME.Sondagem.Dominio.Entidades.Sondagem;
using SME.Sondagem.Dominio.Enums;
using SME.Sondagem.Dominio.ValueObjects;
using SME.Sondagem.Infrastructure.Dtos.Relatorio;
using Xunit;

namespace SME.Sondagem.Dados.Teste.Repositorio.Postgres
{
    public class RepositorioRespostaAlunoTeste : RepositorioBaseTeste
    {
        #region Constantes

        private static readonly int[] QuestoesIdsPadrao = [1, 2];
        private static readonly int[] AlunosIdsPadrao = [10, 20];
        private static readonly int[] AlunoIdUnico = [10];
        private static readonly int[] QuestaoIdUnica = [100];
        private static readonly int[] BimestresEjaCatalogo = [2, 3, 4, 5];

        #endregion

        #region Helpers

        private static Questao CriarQuestao(
            int id,
            TipoQuestao tipo)
        {
            var questao = new Questao(
                questionarioId: 1,
                ordem: 1,
                nome: "Questão",
                observacao: "",
                obrigatorio: true,
                tipo: tipo,
                opcionais: "{}",
                somenteLeitura: false,
                dimensao: 12
            );

            typeof(Questao).GetProperty("Id")!.SetValue(questao, id);
            return questao;
        }

        private  static RespostaAluno CriarRespostaAluno(
            int alunoId,
            int questaoId,
            int sondagemId = 1,
            bool excluido = false,
            string turmaId = "1")
        {
            var contextoEdu = CriarContextoEducacional() with { TurmaId = turmaId };

            var resposta = new RespostaAluno(
                sondagemId,
                alunoId,
                questaoId,
                opcaoRespostaId: 1,
                dataResposta: DateTime.Now,contextoEdu
            );

            typeof(RespostaAluno).GetProperty("Excluido")!.SetValue(resposta, excluido);
            return resposta;
        }

        private  static RepositorioRespostaAluno CriarRepositorio(SondagemDbContext context)
        {
            var auditoriaMock = new Mock<IServicoAuditoria>();
            var contextoBase = CriarConextoBase();
            return new RepositorioRespostaAluno(context, auditoriaMock.Object, contextoBase);
        }

        #endregion

        #region VerificarAlunoTemRespostaPorTipoQuestaoAsync

        [Fact]
        public async Task VerificarAlunoTemRespostaPorTipoQuestaoAsync_deve_retornar_true_quando_existir()
        {
            var context =
                CriarContexto(nameof(VerificarAlunoTemRespostaPorTipoQuestaoAsync_deve_retornar_true_quando_existir));

            var servicoAuditoria = CriarServicoAuditoria();
            var questao = CriarQuestao(1, TipoQuestao.Combo);
            var contextoBase = CriarConextoBase();
            context.Questoes.Add(questao);

            var resposta = CriarRespostaAluno(alunoId: 10, questaoId: 1);
            typeof(RespostaAluno).GetProperty("Questao")!.SetValue(resposta, questao);

            context.RespostasAluno.Add(resposta);
            await context.SaveChangesAsync();

            var repo = new RepositorioRespostaAluno(context, servicoAuditoria,contextoBase);

            var resultado = await repo.VerificarAlunoTemRespostaPorTipoQuestaoAsync(
                alunoId: 10,
                tipoQuestao: TipoQuestao.Combo,
                CancellationToken.None);

            Assert.True(resultado);
        }

        [Fact]
        public async Task VerificarAlunoTemRespostaPorTipoQuestaoAsync_deve_retornar_false_quando_nao_existir()
        {
            var context =
                CriarContexto(
                    nameof(VerificarAlunoTemRespostaPorTipoQuestaoAsync_deve_retornar_false_quando_nao_existir));

            var servicoAuditoria = CriarServicoAuditoria();
            var contextoBase = CriarConextoBase();
            var repo = new RepositorioRespostaAluno(context, servicoAuditoria, contextoBase);

            var resultado = await repo.VerificarAlunoTemRespostaPorTipoQuestaoAsync(
                alunoId: 99,
                tipoQuestao: TipoQuestao.Texto,
                CancellationToken.None);

            Assert.False(resultado);
        }

        #endregion

        #region VerificarAlunosTemRespostaPorTipoQuestaoAsync

        [Fact]
        public async Task VerificarAlunosTemRespostaPorTipoQuestaoAsync_deve_retornar_dicionario_com_true_e_false()
        {
            var context =
                CriarContexto(
                    nameof(VerificarAlunosTemRespostaPorTipoQuestaoAsync_deve_retornar_dicionario_com_true_e_false));

            var servicoAuditoria = CriarServicoAuditoria();

            var questao = CriarQuestao(1, TipoQuestao.LinguaPortuguesaSegundaLingua);
            context.Questoes.Add(questao);

            var opcaoResposta = new OpcaoResposta(
                ordem: 1,
                descricaoOpcaoResposta: "Sim",
                legenda: null,
                corFundo: null,
                corTexto: null
            );
            typeof(OpcaoResposta).GetProperty("Id")!.SetValue(opcaoResposta, 1);
            context.OpcoesResposta.Add(opcaoResposta);

            var resposta = CriarRespostaAluno(alunoId: 1, questaoId: 1);
            typeof(RespostaAluno).GetProperty("Questao")!.SetValue(resposta, questao);
            typeof(RespostaAluno).GetProperty("OpcaoResposta")!.SetValue(resposta, opcaoResposta);

            context.RespostasAluno.Add(resposta);
            await context.SaveChangesAsync();
            var contextoBase = CriarConextoBase();
            var repo = new RepositorioRespostaAluno(context, servicoAuditoria, contextoBase);

            var alunosIds = new List<int> { 1, 2 };

            var resultado = await repo.VerificarAlunosPossuiLinguaPortuguesaAsync(
                alunosIds,
                questao,
                "1",
                CancellationToken.None);

            Assert.Equal(2, resultado.Count);
            Assert.True(resultado[1]);
            Assert.False(resultado[2]);

        }

        [Fact]
        public async Task VerificarAlunosPossuiLinguaPortuguesaAsync_deve_considerar_apenas_turma_informada()
        {
            var context = CriarContexto(
                nameof(VerificarAlunosPossuiLinguaPortuguesaAsync_deve_considerar_apenas_turma_informada));

            var questao = CriarQuestao(1, TipoQuestao.LinguaPortuguesaSegundaLingua);
            var opcaoSim = new OpcaoResposta(1, "Sim", null, null, null) { Id = 1 };
            var respostaOutraTurma = CriarRespostaAluno(1, 1, turmaId: "2");

            typeof(RespostaAluno).GetProperty("Questao")!.SetValue(respostaOutraTurma, questao);
            typeof(RespostaAluno).GetProperty("OpcaoResposta")!.SetValue(respostaOutraTurma, opcaoSim);

            context.Questoes.Add(questao);
            context.OpcoesResposta.Add(opcaoSim);
            context.RespostasAluno.Add(respostaOutraTurma);
            await context.SaveChangesAsync();

            var repo = CriarRepositorio(context);

            var resultado = await repo.VerificarAlunosPossuiLinguaPortuguesaAsync(
                [1],
                questao,
                "1",
                CancellationToken.None);

            Assert.False(resultado[1]);
        }

        #endregion

        #region ObterRespostasAlunosPorQuestoesAsync

        [Fact]
        public async Task ObterRespostasAlunosPorQuestoesAsync_deve_retornar_dicionario_com_chave_composta()
        {
            var context =
                CriarContexto(nameof(ObterRespostasAlunosPorQuestoesAsync_deve_retornar_dicionario_com_chave_composta));

            var servicoAuditoria = CriarServicoAuditoria();
            var resposta1 = CriarRespostaAluno(alunoId: 10, questaoId: 100, sondagemId: 1);
            var resposta2 = CriarRespostaAluno(alunoId: 20, questaoId: 200, sondagemId: 1);

            context.RespostasAluno.AddRange(resposta1, resposta2);
            await context.SaveChangesAsync();
            var contextoBase = CriarConextoBase();
            var repo = new RepositorioRespostaAluno(context, servicoAuditoria, contextoBase);

            var resultado = await repo.ObterRespostasAlunosPorQuestoesAsync(
                codigosAlunos: new List<long> { 10, 20 },
                questoesIds: new List<long> { 100, 200 },
                sondagemId: 1,
                turmaId: "1",
                CancellationToken.None);

            Assert.Equal(2, resultado.Count);
            Assert.Contains((10L, 100L, 2), resultado.Keys);
            Assert.Contains((20L, 200L, 2), resultado.Keys);
        }

        [Fact]
        public async Task ObterRespostasAlunosPorQuestoesAsync_nao_deve_retornar_respostas_excluidas()
        {
            var context =
                CriarContexto(nameof(ObterRespostasAlunosPorQuestoesAsync_nao_deve_retornar_respostas_excluidas));

            var servicoAuditoria = CriarServicoAuditoria();
            var resposta = CriarRespostaAluno(alunoId: 10, questaoId: 100, sondagemId: 1, excluido: true);

            context.RespostasAluno.Add(resposta);
            await context.SaveChangesAsync();
            var contextoBase = CriarConextoBase();
            var repo = new RepositorioRespostaAluno(context, servicoAuditoria, contextoBase);

            var resultado = await repo.ObterRespostasAlunosPorQuestoesAsync(
                codigosAlunos: new List<long> { 10 },
                questoesIds: new List<long> { 100 },
                sondagemId: 1,
                turmaId: "1",
                CancellationToken.None);

            Assert.Empty(resultado);
        }

        [Fact]
        public async Task ObterRespostasAlunosPorQuestoesAsync_deve_retornar_apenas_resposta_da_turma_informada()
        {
            var context = CriarContexto(
                nameof(ObterRespostasAlunosPorQuestoesAsync_deve_retornar_apenas_resposta_da_turma_informada));

            var respostaTurmaAtual = CriarRespostaAluno(10, 100, turmaId: "1");
            var respostaTurmaAnterior = CriarRespostaAluno(10, 100, turmaId: "2");

            context.RespostasAluno.AddRange(respostaTurmaAtual, respostaTurmaAnterior);
            await context.SaveChangesAsync();

            var repo = CriarRepositorio(context);

            var resultado = await repo.ObterRespostasAlunosPorQuestoesAsync(
                [10],
                [100],
                1,
                "1",
                CancellationToken.None);

            var resposta = Assert.Single(resultado).Value;
            Assert.Equal(respostaTurmaAtual.Id, resposta.Id);
            Assert.Equal("1", resposta.TurmaId);
        }

        #endregion

        [Fact]
        public async Task ObterRespostasPorSondagemEAlunosAsync_DeveRetornarVazio_QuandoAlunosIdsVazio()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasPorSondagemEAlunosAsync_DeveRetornarVazio_QuandoAlunosIdsVazio));
            var repo = CriarRepositorio(context);

            // Act
            var resultado = await repo.ObterRespostasPorSondagemEAlunosAsync(
                sondagemId: 1,
                turmaId: "1",
                alunosIds: [],
                questoesIds: QuestoesIdsPadrao
            );

            // Assert
            Assert.Empty(resultado);
        }

        [Fact]
        public async Task ObterRespostasPorSondagemEAlunosAsync_DeveRetornarVazio_QuandoQuestoesIdsVazio()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasPorSondagemEAlunosAsync_DeveRetornarVazio_QuandoQuestoesIdsVazio));
            var repo = CriarRepositorio(context);

            // Act
            var resultado = await repo.ObterRespostasPorSondagemEAlunosAsync(
                sondagemId: 1,
                turmaId: "1",
                alunosIds: AlunosIdsPadrao,
                questoesIds: []
            );

            // Assert
            Assert.Empty(resultado);
        }

        [Fact]
        public async Task ObterRespostasPorSondagemEAlunosAsync_DeveRetornarRespostasCorretas()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasPorSondagemEAlunosAsync_DeveRetornarRespostasCorretas));

            var contextoEdu = CriarContextoEducacional();

            var respostaValida = new RespostaAluno(
                sondagemId: 1,
                alunoId: 10,
                questaoId: 100,
                opcaoRespostaId: 1,
                dataResposta: DateTime.Now,
                contextoEdu
            );

            var respostaOutroAluno = new RespostaAluno(
                sondagemId: 1,
                alunoId: 99,
                questaoId: 100,
                opcaoRespostaId: 1,
                dataResposta: DateTime.Now,
                contextoEdu
            );

            var respostaOutraQuestao = new RespostaAluno(
                sondagemId: 1,
                alunoId: 10,
                questaoId: 999,
                opcaoRespostaId: 1,
                dataResposta: DateTime.Now,
                contextoEdu
            );

            var respostaExcluida = new RespostaAluno(
                sondagemId: 1,
                alunoId: 10,
                questaoId: 100,
                opcaoRespostaId: 1,
                dataResposta: DateTime.Now,
                contextoEdu
            );
            respostaExcluida.Excluido = true;

            context.RespostasAluno.AddRange(
                respostaValida,
                respostaOutroAluno,
                respostaOutraQuestao,
                respostaExcluida
            );
            await context.SaveChangesAsync();

            var repo = CriarRepositorio(context);

            // Act
            var resultado = await repo.ObterRespostasPorSondagemEAlunosAsync(
                sondagemId: 1,
                turmaId: "1",
                alunosIds: AlunoIdUnico,
                questoesIds: QuestaoIdUnica
            );

            // Assert
            var lista = resultado.ToList();

            Assert.Single(lista);
            Assert.Equal(respostaValida.Id, lista[0].Id);
        }

        [Fact]
        public async Task ObterRespostasPorSondagemEAlunosAsync_DeveRetornarApenasRespostasDaTurmaInformada()
        {
            var context = CriarContexto(
                nameof(ObterRespostasPorSondagemEAlunosAsync_DeveRetornarApenasRespostasDaTurmaInformada));

            var respostaTurmaAtual = CriarRespostaAluno(10, 100, turmaId: "1");
            var respostaTurmaAnterior = CriarRespostaAluno(10, 100, turmaId: "2");

            context.RespostasAluno.AddRange(respostaTurmaAtual, respostaTurmaAnterior);
            await context.SaveChangesAsync();

            var repo = CriarRepositorio(context);

            var resultado = await repo.ObterRespostasPorSondagemEAlunosAsync(
                1,
                "1",
                [10],
                [100]);

            var resposta = Assert.Single(resultado);
            Assert.Equal(respostaTurmaAtual.Id, resposta.Id);
            Assert.Equal("1", resposta.TurmaId);
        }

        #region ObterRespostasParaRelatorioConsolidadoAsync

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_DeveFiltrarPorAnoLetivo()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_DeveFiltrarPorAnoLetivo));
            
            var compCurricular = new ComponenteCurricular("Português", null, "1", 1);
            typeof(ComponenteCurricular).GetProperty("Id")!.SetValue(compCurricular, 1);
            context.ComponentesCurriculares.Add(compCurricular);

            var proficiencia = new SME.Sondagem.Dominio.Entidades.Proficiencia("Leitura", 1, 1);
            typeof(SME.Sondagem.Dominio.Entidades.Proficiencia).GetProperty("Id")!.SetValue(proficiencia, 1);
            context.Proficiencias.Add(proficiencia);

            var sondagem = new Dominio.Entidades.Sondagem.Sondagem("Sondagem", DateTime.Now);
            typeof(Dominio.Entidades.Sondagem.Sondagem).GetProperty("Id")!.SetValue(sondagem, 1);
            context.Sondagens.Add(sondagem);

            var questionario = new Questionario("Questionario", TipoQuestionario.SondagemLeitura, 2026, 1, 1, 1);
            typeof(Questionario).GetProperty("Id")!.SetValue(questionario, 1);
            context.Questionarios.Add(questionario);

            var questao = new Questao(1, 1, "Questao", "", true, TipoQuestao.Combo, "{}", false, 12);
            typeof(Questao).GetProperty("Id")!.SetValue(questao, 1);
            context.Questoes.Add(questao);

            var opcao = new OpcaoResposta(1, "Desc", "L", null, null);
            typeof(OpcaoResposta).GetProperty("Id")!.SetValue(opcao, 1);
            context.OpcoesResposta.Add(opcao);

            // r1: AnoLetivo 2026 (via contextoEducacional)
            var r1 = CriarRespostaAluno(alunoId: 1, questaoId: 1, sondagemId: 1);
            
            // r2: AnoLetivo 2025 (override)
            var contexto2025 = new ContextoEducacional { TurmaId = "1", UeId = "3", DreId = "2", AnoLetivo = 2025, ModalidadeId = 4, BimestreId = 2 };
            var r2 = new RespostaAluno(1, 2, 1, 1, DateTime.Now, contexto2025);

            context.RespostasAluno.AddRange(r1, r2);
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto { AnoLetivo = 2026, DresAbrangencia = ["2"], UesAbrangencia = ["3"] };
            var resultado = await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro);

            // Assert
            var lista = resultado.ToList();
            Assert.Single(lista);
            Assert.Equal(2026, lista[0].AnoLetivo);
        }

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_DeveProjetarCorretamenteParaDto()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_DeveProjetarCorretamenteParaDto));
            
            var compCurricular = new ComponenteCurricular("Português", null, "1", 1);
            typeof(ComponenteCurricular).GetProperty("Id")!.SetValue(compCurricular, 1);
            context.ComponentesCurriculares.Add(compCurricular);

            var proficiencia = new SME.Sondagem.Dominio.Entidades.Proficiencia("Leitura", 1, 1);
            typeof(SME.Sondagem.Dominio.Entidades.Proficiencia).GetProperty("Id")!.SetValue(proficiencia, 1);
            context.Proficiencias.Add(proficiencia);

            var sondagem = new Dominio.Entidades.Sondagem.Sondagem("Sondagem", DateTime.Now);
            typeof(Dominio.Entidades.Sondagem.Sondagem).GetProperty("Id")!.SetValue(sondagem, 1);
            context.Sondagens.Add(sondagem);

            var questionario = new Questionario("Questionario", TipoQuestionario.SondagemLeitura, 2026, 1, 1, 1);
            typeof(Questionario).GetProperty("Id")!.SetValue(questionario, 1);
            context.Questionarios.Add(questionario);

            var questao = new Questao(1, 1, "Questao", "", true, TipoQuestao.Combo, "{}", false, 12);
            typeof(Questao).GetProperty("Id")!.SetValue(questao, 1);
            context.Questoes.Add(questao);

            var opcao = new OpcaoResposta(1, "Opcao", "L", null, null);
            typeof(OpcaoResposta).GetProperty("Id")!.SetValue(opcao, 1);
            context.OpcoesResposta.Add(opcao);

            var raca = new RacaCor { Descricao = "Indígena", CodigoEolRacaCor = 5 };
            typeof(RacaCor).GetProperty("Id")!.SetValue(raca, 5);
            context.RacaCor.Add(raca);

            var contextoEdu = new ContextoEducacional { TurmaId = "1", UeId = "3", DreId = "2", AnoLetivo = 2026, ModalidadeId = 4, BimestreId = 2, RacaCorId = 5 };
            var resposta = new RespostaAluno(1, 100, 1, 1, DateTime.Now, contextoEdu);

            context.RespostasAluno.Add(resposta);
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto { DresAbrangencia = ["2"], UesAbrangencia = ["3"] };
            var resultado = await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro);

            // Assert
            var dto = resultado.First();
            Assert.Equal(5, dto.RacaCorId);
            Assert.Equal("Opcao", dto.OpcaoRespostaDescricao);
        }

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_NaoDeveRetornarExcluidos()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_NaoDeveRetornarExcluidos));
            var resposta = CriarRespostaAluno(1, 1);
            resposta.Excluido = true;

            context.RespostasAluno.Add(resposta);
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var resultado = await repo.ObterRespostasParaRelatorioConsolidadoAsync(new FiltroConsolidadoDto());

            // Assert
            Assert.Empty(resultado);
        }

        [Theory]
        [InlineData(1, new[] { 2, 3 })]
        [InlineData(2, new[] { 4, 5 })]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_Eja_SemBimestreInformado_DeveFiltrarPorSemestre(int semestre, int[] bimestresEsperados)
        {
            // Arrange
            var context = CriarContexto($"{nameof(ObterRespostasParaRelatorioConsolidadoAsync_Eja_SemBimestreInformado_DeveFiltrarPorSemestre)}_{semestre}");

            var compCurricular = new ComponenteCurricular("Português", null, "1", 1);
            typeof(ComponenteCurricular).GetProperty("Id")!.SetValue(compCurricular, 1);
            context.ComponentesCurriculares.Add(compCurricular);

            var proficiencia = new SME.Sondagem.Dominio.Entidades.Proficiencia("Leitura", 1, 1);
            typeof(SME.Sondagem.Dominio.Entidades.Proficiencia).GetProperty("Id")!.SetValue(proficiencia, 1);
            context.Proficiencias.Add(proficiencia);

            var sondagem = new Dominio.Entidades.Sondagem.Sondagem("Sondagem", DateTime.Now);
            typeof(Dominio.Entidades.Sondagem.Sondagem).GetProperty("Id")!.SetValue(sondagem, 1);
            context.Sondagens.Add(sondagem);

            var questionario = new Questionario("Questionario", TipoQuestionario.SondagemLeitura, 2026, 1, 1, 1);
            typeof(Questionario).GetProperty("Id")!.SetValue(questionario, 1);
            context.Questionarios.Add(questionario);

            var questao = new Questao(1, 1, "Questao", "", true, TipoQuestao.Combo, "{}", false, 12);
            typeof(Questao).GetProperty("Id")!.SetValue(questao, 1);
            context.Questoes.Add(questao);

            var opcao = new OpcaoResposta(1, "Desc", "L", null, null);
            typeof(OpcaoResposta).GetProperty("Id")!.SetValue(opcao, 1);
            context.OpcoesResposta.Add(opcao);

            const int modalidadeEja = 3;
            var respostasPorBimestre = BimestresEjaCatalogo.Select((bimestreId, i) =>
            {
                var semestreDaResposta = bimestreId <= 3 ? 1 : 2;
                var contexto = new ContextoEducacional
                {
                    TurmaId = "1",
                    UeId = "3",
                    DreId = "2",
                    AnoLetivo = 2026,
                    ModalidadeId = modalidadeEja,
                    BimestreId = bimestreId,
                    SemestreId = semestreDaResposta
                };
                return new RespostaAluno(1, i + 1, 1, 1, DateTime.Now, contexto);
            }).ToList();

            context.RespostasAluno.AddRange(respostasPorBimestre);
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto
            {
                AnoLetivo = 2026,
                Modalidade = modalidadeEja,
                SemestreId = semestre,
                DresAbrangencia = ["2"],
                UesAbrangencia = ["3"]
            };
            var resultado = await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro);

            // Assert
            var bimestresRetornados = resultado.Select(r => r.BimestreId!.Value).OrderBy(x => x).ToList();
            Assert.Equal(bimestresEsperados.OrderBy(x => x), bimestresRetornados);
        }

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_DeveAgruparRespostasIguaisComQuantidade()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_DeveAgruparRespostasIguaisComQuantidade));
            SemearDadosBaseRelatorio(context);

            var bimestre2 = CriarContextoEducacional() with { AnoTurma = 2 };
            var bimestre3 = bimestre2 with { BimestreId = 3 };

            context.RespostasAluno.AddRange(
                new RespostaAluno(1, 1, 1, 1, DateTime.Now, bimestre2),
                new RespostaAluno(1, 2, 1, 1, DateTime.Now, bimestre2),
                new RespostaAluno(1, 3, 1, 1, DateTime.Now, bimestre2),
                new RespostaAluno(1, 4, 1, 1, DateTime.Now, bimestre3));
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto { DresAbrangencia = ["2"], UesAbrangencia = ["3"] };
            var resultado = (await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro)).ToList();

            // Assert
            Assert.Equal(2, resultado.Count);
            Assert.Equal(3, resultado.Single(r => r.BimestreId == 2).Quantidade);
            Assert.Equal(1, resultado.Single(r => r.BimestreId == 3).Quantidade);
            Assert.All(resultado, r =>
            {
                Assert.Equal("Questao (2º ano)", r.QuestaoNome);
                var opcao = Assert.Single(r.OpcoesDisponiveis!);
                Assert.Equal(1, opcao.Id);
                Assert.Equal("Desc", opcao.Descricao);
            });
        }

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_ComAnoTurma_DeveAgruparPorTurma()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_ComAnoTurma_DeveAgruparPorTurma));
            SemearDadosBaseRelatorio(context);

            var turma100 = CriarContextoEducacional() with { AnoTurma = 2, TurmaId = "100" };
            var turma200 = turma100 with { TurmaId = "200" };

            context.RespostasAluno.AddRange(
                new RespostaAluno(1, 1, 1, 1, DateTime.Now, turma100),
                new RespostaAluno(1, 2, 1, 1, DateTime.Now, turma100),
                new RespostaAluno(1, 3, 1, 1, DateTime.Now, turma200));
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto { DresAbrangencia = ["2"], UesAbrangencia = ["3"], AnoTurma = [2] };
            var resultado = (await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro)).ToList();

            // Assert
            Assert.Equal(2, resultado.Count);
            Assert.Equal(2, resultado.Single(r => r.TurmaId == "100").Quantidade);
            Assert.Equal(1, resultado.Single(r => r.TurmaId == "200").Quantidade);
        }

        [Fact]
        public async Task ObterRespostasParaRelatorioConsolidadoAsync_SemAnoTurma_NaoDeveAgruparPorTurma()
        {
            // Arrange
            var context = CriarContexto(nameof(ObterRespostasParaRelatorioConsolidadoAsync_SemAnoTurma_NaoDeveAgruparPorTurma));
            SemearDadosBaseRelatorio(context);

            context.RespostasAluno.AddRange(
                CriarRespostaAluno(alunoId: 1, questaoId: 1, turmaId: "100"),
                CriarRespostaAluno(alunoId: 2, questaoId: 1, turmaId: "200"));
            await context.SaveChangesAsync();
            var repo = CriarRepositorio(context);

            // Act
            var filtro = new FiltroConsolidadoDto { DresAbrangencia = ["2"], UesAbrangencia = ["3"] };
            var resultado = (await repo.ObterRespostasParaRelatorioConsolidadoAsync(filtro)).ToList();

            // Assert
            var linha = Assert.Single(resultado);
            Assert.Equal(2, linha.Quantidade);
            Assert.Null(linha.TurmaId);
        }

        private static void SemearDadosBaseRelatorio(SondagemDbContext context)
        {
            var compCurricular = new ComponenteCurricular("Português", null, "1", 1);
            typeof(ComponenteCurricular).GetProperty("Id")!.SetValue(compCurricular, 1);
            context.ComponentesCurriculares.Add(compCurricular);

            var proficiencia = new SME.Sondagem.Dominio.Entidades.Proficiencia("Leitura", 1, 1);
            typeof(SME.Sondagem.Dominio.Entidades.Proficiencia).GetProperty("Id")!.SetValue(proficiencia, 1);
            context.Proficiencias.Add(proficiencia);

            var sondagem = new Dominio.Entidades.Sondagem.Sondagem("Sondagem", DateTime.Now);
            typeof(Dominio.Entidades.Sondagem.Sondagem).GetProperty("Id")!.SetValue(sondagem, 1);
            context.Sondagens.Add(sondagem);

            var questionario = new Questionario("Questionario", TipoQuestionario.SondagemLeitura, 2026, 1, 1, 1);
            typeof(Questionario).GetProperty("Id")!.SetValue(questionario, 1);
            context.Questionarios.Add(questionario);

            var questao = new Questao(1, 1, "Questao", "", true, TipoQuestao.Combo, "{}", false, 12);
            typeof(Questao).GetProperty("Id")!.SetValue(questao, 1);
            context.Questoes.Add(questao);

            var opcao = new OpcaoResposta(1, "Desc", "L", null, null);
            typeof(OpcaoResposta).GetProperty("Id")!.SetValue(opcao, 1);
            context.OpcoesResposta.Add(opcao);

            context.QuestoesOpcoesResposta.Add(new QuestaoOpcaoResposta(questaoId: 1, opcaoRespostaId: 1, ordem: 1));
        }

        #endregion

        private static ContextoEducacional CriarContextoEducacional()
        {
            return new ContextoEducacional
            {
                TurmaId = "1",
                UeId = "3",
                DreId = "2",
                AnoLetivo = 2026,
                ModalidadeId = 4,
                RacaCorId = 1,
                GeneroSexoId = 1,
                BimestreId = 2
            };
        }

    }
}

using Elastic.Clients.Elasticsearch;
using Moq;
using SME.Sondagem.Dados.Repositorio.Elastic;
using SME.Sondagem.Dominio.Enums;
using SME.Sondagem.Infra.Dtos.Questionario;
using SME.Sondagem.Infra.Interfaces;
using Xunit;

namespace SME.Sondagem.Dados.Testes.Repositorio.Elastic
{
    internal class RepositorioElasticAlunoTestDouble : RepositorioElasticAluno
    {
        public List<AlunoElasticDto> Itens { get; } = new();

        public RepositorioElasticAlunoTestDouble(IServicoTelemetria servicoTelemetria, ElasticsearchClient elasticClient)
            : base(servicoTelemetria, elasticClient) { }

        protected override bool EhRespostaValida<TResponse>(SearchResponse<TResponse> response) => true;

        protected override IReadOnlyCollection<TResponse> ObterDocumentos<TResponse>(SearchResponse<TResponse> response)
        {
            if (typeof(TResponse) == typeof(AlunoElasticDto))
                return (IReadOnlyCollection<TResponse>)(object)Itens;

            return base.ObterDocumentos(response);
        }
    }

    public class RepositorioElasticAlunoTeste
    {
        private readonly Mock<IServicoTelemetria> _mockServicoTelemetria;
        private readonly Mock<ElasticsearchClient> _mockElasticClient;
        private readonly RepositorioElasticAlunoTestDouble _repositorio;

        private static readonly DateTime DataSituacaoValida = DateTime.UtcNow.AddDays(-1);
        private static readonly int SituacaoAtivo = (int)SituacaoMatriculaAluno.Ativo;
        private static readonly int SituacaoRemanejadoSaida = (int)SituacaoMatriculaAluno.RemanejadoSaida;

        public RepositorioElasticAlunoTeste()
        {
            _mockServicoTelemetria = new Mock<IServicoTelemetria>();

            var settings = new ElasticsearchClientSettings(new Uri("http://localhost:9200"));
            _mockElasticClient = new Mock<ElasticsearchClient>(settings);

            _repositorio = new RepositorioElasticAlunoTestDouble(
                _mockServicoTelemetria.Object,
                _mockElasticClient.Object
            );
        }

        [Fact]
        public void Construtor_DeveInicializarCorretamente()
        {
            var repositorio = new RepositorioElasticAluno(
                _mockServicoTelemetria.Object,
                _mockElasticClient.Object
            );

            Assert.NotNull(repositorio);
        }

        [Fact]
        public void Construtor_DeveLancarExcecao_QuandoServicoTelemetriaForNulo()
        {
            _ = Assert.Throws<ArgumentNullException>(() =>
                new RepositorioElasticAluno(null!, _mockElasticClient.Object));
        }

        [Fact]
        public void Construtor_DeveLancarExcecao_QuandoElasticClientForNulo()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new RepositorioElasticAluno(_mockServicoTelemetria.Object, null!));
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarAlunosDistintos_QuandoExistiremAlunos()
        {
            var idTurma = 123;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            var alunosEsperados = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Aluno 1", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 101, NomeAluno = "Aluno 1", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 102, NomeAluno = "Aluno 2", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunosEsperados);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            Assert.NotNull(resultado);
            var listaResultado = resultado.ToList();
            Assert.Equal(3, listaResultado.Count);
            Assert.Contains(listaResultado, a => a.CodigoAluno == 1);
            Assert.Contains(listaResultado, a => a.CodigoAluno == 2);

            VerificarChamadaTelemetria("Obter alunos por Id da turma", Times.Once());
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarListaVazia_QuandoNaoExistiremAlunos()
        {
            var idTurma = 999;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>());

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            Assert.NotNull(resultado);
            Assert.Empty(resultado);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveChamarTelemetriaComParametrosCorretos()
        {
            var idTurma = 456;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>());

            await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            _mockServicoTelemetria.Verify(
                x => x.RegistrarComRetornoAsync<SearchResponse<AlunoElasticDto>>(
                    It.IsAny<Func<Task<object>>>(),
                    "Elastic",
                    "Obter alunos por Id da turma",
                    It.IsAny<string>(),
                    It.Is<string>(s => s.Contains(idTurma.ToString()))),
                Times.Once);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveAplicarFiltroCorreto()
        {
            var idTurma = 789;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            var alunosDaTurma = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 10, CodigoTurma = idTurma, NomeAluno = "Aluno Turma Correta", CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunosDaTurma);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            Assert.NotNull(resultado);
            Assert.All(resultado, aluno => Assert.Equal(idTurma, aluno.CodigoTurma));
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveManterApenasUmRegistroPorCodigoMatricula()
        {
            var idTurma = 100;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            var alunosComDuplicatas = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Aluno 1", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Aluno 1 Dup", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 200, NomeAluno = "Aluno 2", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 200, NomeAluno = "Aluno 2 Dup", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunosComDuplicatas);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            var listaResultado = resultado.ToList();
            Assert.Equal(2, listaResultado.Count);
            Assert.Single(listaResultado, a => a.CodigoAluno == 1);
            Assert.Single(listaResultado, a => a.CodigoAluno == 2);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(100)]
        [InlineData(9999)]
        public async Task ObterAlunosPorIdTurma_DeveFuncionarComDiferentesIdsTurma(int idTurma)
        {
            var cancellationToken = CancellationToken.None;
            int anoLetivo = DateTime.Now.Year;
            var alunos = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = (int)SituacaoMatriculaAluno.Ativo, CodigoTurma = idTurma, NomeAluno = "Aluno Teste", CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunos);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            Assert.NotNull(resultado);
            Assert.Single(resultado);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarRegistroMaisRecente_QuandoHouverDuplicatasDeMatricula()
        {
            var idTurma = 555;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;
            var dataMaisRecente = DataSituacaoValida;
            var dataMaisAntiga = DataSituacaoValida.AddDays(-10);

            var alunosComDuplicatas = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Registro Antigo", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = dataMaisAntiga },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Registro Recente", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = dataMaisRecente }
            };

            ConfigurarMocksParaRetornar(alunosComDuplicatas);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            var listaResultado = resultado.ToList();
            Assert.Single(listaResultado);
            Assert.Equal(100, listaResultado.First().CodigoMatricula);
            Assert.Equal("Registro Recente", listaResultado.First().NomeAluno);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DevePreservarDadosCompletos_DosPrimeiroRegistros()
        {
            var idTurma = 888;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;
            var dataEsperada = new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc);

            var alunos = new List<AlunoElasticDto>
            {
                new AlunoElasticDto
                {
                    CodigoAluno = 5,
                    CodigoMatricula = 500,
                    NomeAluno = "João Silva",
                    NomeSocialAluno = "João",
                    NumeroAlunoChamada = "10",
                    DataNascimento = dataEsperada,
                    CodigoTurma = idTurma,
                    CodigoSituacaoMatricula = SituacaoAtivo,
                    DataSituacao = DataSituacaoValida
                }
            };

            ConfigurarMocksParaRetornar(alunos);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            var aluno = resultado.First();
            Assert.Equal(5, aluno.CodigoAluno);
            Assert.Equal(500, aluno.CodigoMatricula);
            Assert.Equal("João Silva", aluno.NomeAluno);
            Assert.Equal("João", aluno.NomeSocialAluno);
            Assert.Equal("10", aluno.NumeroAlunoChamada);
            Assert.Equal(dataEsperada, aluno.DataNascimento);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarAtivosERemanejados_QuandoSituacaoForPermitida()
        {
            var idTurma = 200;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            var alunos = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Ativo", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 200, NomeAluno = "Remanejado", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoRemanejadoSaida, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 3, CodigoMatricula = 300, NomeAluno = "Inativo", CodigoTurma = idTurma, CodigoSituacaoMatricula = 0, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunos);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            var listaResultado = resultado.ToList();
            Assert.Equal(2, listaResultado.Count);
            Assert.Contains(listaResultado, aluno => aluno.NomeAluno == "Ativo");
            Assert.Contains(listaResultado, aluno => aluno.NomeAluno == "Remanejado");
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveExcluirAlunos_QuandoSituacaoNaoForAtivaOuRemanejadoSaida()
        {
            var idTurma = 200;
            int anoLetivo = DateTime.Now.Year;
            var cancellationToken = CancellationToken.None;

            var alunos = new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, NomeAluno = "Ativo", CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 200, NomeAluno = "Inativo", CodigoTurma = idTurma, CodigoSituacaoMatricula = 0, DataSituacao = DataSituacaoValida }
            };

            ConfigurarMocksParaRetornar(alunos);

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, cancellationToken);

            var listaResultado = resultado.ToList();
            Assert.Single(listaResultado);
            Assert.Equal("Ativo", listaResultado.First().NomeAluno);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarRematriculados_QuandoTodaTurmaForRematriculada()
        {
            var idTurma = 300;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 2, CodigoMatricula = 200, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            Assert.Equal(2, resultado.Count());
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveConsiderarSituacaoMaisRecente_QuandoMatriculaVirarRematriculado()
        {
            var idTurma = 301;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida.AddDays(-10) },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal((int)SituacaoMatriculaAluno.Rematriculado, aluno.CodigoSituacaoMatricula);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarPendenteRematricula_QuandoMatriculaVirarPendenteRematricula()
        {
            var idTurma = 303;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida.AddDays(-10) },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.PendenteRematricula, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal((int)SituacaoMatriculaAluno.PendenteRematricula, aluno.CodigoSituacaoMatricula);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveRetornarConcluido_QuandoMatriculaVirarConcluido()
        {
            var idTurma = 3026440;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida.AddDays(-60) },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida.AddDays(-30) },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Concluido, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal((int)SituacaoMatriculaAluno.Concluido, aluno.CodigoSituacaoMatricula);
        }

        [Theory]
        [InlineData((int)SituacaoMatriculaAluno.Transferido)]
        [InlineData((int)SituacaoMatriculaAluno.Desistente)]
        [InlineData((int)SituacaoMatriculaAluno.NaoCompareceu)]
        [InlineData((int)SituacaoMatriculaAluno.Deslocamento)]
        [InlineData((int)SituacaoMatriculaAluno.SemContinuidade)]
        public async Task ObterAlunosPorIdTurma_DeveContinuarExcluindoSituacoesForaDaRegra(int situacao)
        {
            var idTurma = 302;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = situacao, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            Assert.Empty(resultado);
        }

        [Theory]
        [InlineData(-5)]
        [InlineData(5)]
        public async Task ObterAlunosPorIdTurma_DeveManterAtivo_QuandoAlunoTambemTiverMatriculaRematriculada(int diasDiferenca)
        {
            var idTurma = 303;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 101, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida.AddDays(diasDiferenca) }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal(101, aluno.CodigoMatricula);
            Assert.Equal(SituacaoAtivo, aluno.CodigoSituacaoMatricula);
        }

        [Theory]
        [InlineData(-5, 100)]
        [InlineData(5, 101)]
        [InlineData(0, 101)]
        public async Task ObterAlunosPorIdTurma_DeveManterRegistroMaisRecente_EntreRematriculadoERemanejado(int diasRemanejado, int matriculaEsperada)
        {
            var idTurma = 306;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 101, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoRemanejadoSaida, DataSituacao = DataSituacaoValida.AddDays(diasRemanejado) }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal(matriculaEsperada, aluno.CodigoMatricula);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveManterMatriculaMaisRecente_QuandoAlunoTiverDuasMatriculasRematriculadas()
        {
            var idTurma = 304;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida.AddDays(-5) },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 101, CodigoTurma = idTurma, CodigoSituacaoMatricula = (int)SituacaoMatriculaAluno.Rematriculado, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            var aluno = Assert.Single(resultado);
            Assert.Equal(101, aluno.CodigoMatricula);
        }

        [Fact]
        public async Task ObterAlunosPorIdTurma_DeveManterAtivoERemanejado_QuandoAlunoTiverDuasMatriculasSemRematriculado()
        {
            var idTurma = 305;
            int anoLetivo = DateTime.Now.Year;

            ConfigurarMocksParaRetornar(new List<AlunoElasticDto>
            {
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 100, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoAtivo, DataSituacao = DataSituacaoValida },
                new AlunoElasticDto { CodigoAluno = 1, CodigoMatricula = 101, CodigoTurma = idTurma, CodigoSituacaoMatricula = SituacaoRemanejadoSaida, DataSituacao = DataSituacaoValida }
            });

            var resultado = await _repositorio.ObterAlunosPorIdTurma(idTurma, anoLetivo, CancellationToken.None);

            Assert.Equal(2, resultado.Count());
        }

        #region Métodos Auxiliares

        private void ConfigurarMocksParaRetornar(List<AlunoElasticDto> documentos)
        {
            _repositorio.Itens.Clear();
            _repositorio.Itens.AddRange(documentos);

            var responseType = typeof(SearchResponse<AlunoElasticDto>);
            var response = (SearchResponse<AlunoElasticDto>)Activator.CreateInstance(responseType, nonPublic: true)!;

            _mockServicoTelemetria
                .Setup(x => x.RegistrarComRetornoAsync<SearchResponse<AlunoElasticDto>>(
                    It.IsAny<Func<Task<object>>>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()))
                .Callback((Func<Task<object>> func, string _, string _, string _, string _) =>
                {
                    try
                    {
                        func().GetAwaiter().GetResult();
                    }
                    catch
                    {
                    }
                })
                .ReturnsAsync(response);
        }

        private void VerificarChamadaTelemetria(string nomeConsulta, Times times)
        {
            _mockServicoTelemetria.Verify(
                x => x.RegistrarComRetornoAsync<SearchResponse<AlunoElasticDto>>(
                    It.IsAny<Func<Task<object>>>(),
                    "Elastic",
                    nomeConsulta,
                    It.IsAny<string>(),
                    It.IsAny<string>()),
                times);
        }

        #endregion
    }
}

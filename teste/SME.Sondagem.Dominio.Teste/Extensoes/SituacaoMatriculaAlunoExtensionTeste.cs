using SME.Sondagem.Dominio.Enums;
using Xunit;

namespace SME.Sondagem.Dominio.Teste.Extensoes;

public class SituacaoMatriculaAlunoExtensionTeste
{
    [Theory]
    [InlineData(SituacaoMatriculaAluno.Ativo)]
    [InlineData(SituacaoMatriculaAluno.Rematriculado)]
    [InlineData(SituacaoMatriculaAluno.PendenteRematricula)]
    [InlineData(SituacaoMatriculaAluno.Concluido)]
    public void EhCursandoTurma_DeveRetornarTrue_QuandoSituacaoPermitirCurso(SituacaoMatriculaAluno situacao)
    {
        Assert.True(situacao.EhCursandoTurma());
        Assert.True(((int)situacao).EhCursandoTurma());
    }

    [Theory]
    [InlineData(SituacaoMatriculaAluno.Desistente)]
    [InlineData(SituacaoMatriculaAluno.Transferido)]
    [InlineData(SituacaoMatriculaAluno.RemanejadoSaida)]
    [InlineData((SituacaoMatriculaAluno)99)]
    public void EhCursandoTurma_DeveRetornarFalse_QuandoSituacaoNaoPermitirCurso(SituacaoMatriculaAluno situacao)
    {
        Assert.False(situacao.EhCursandoTurma());
        Assert.False(((int)situacao).EhCursandoTurma());
    }

    [Theory]
    [InlineData(SituacaoMatriculaAluno.Ativo)]
    [InlineData(SituacaoMatriculaAluno.Rematriculado)]
    [InlineData(SituacaoMatriculaAluno.PendenteRematricula)]
    [InlineData(SituacaoMatriculaAluno.Concluido)]
    [InlineData(SituacaoMatriculaAluno.RemanejadoSaida)]
    public void EhListadoNaTurma_DeveRetornarTrue_ParaSituacoesListadas(SituacaoMatriculaAluno situacao)
    {
        Assert.True(situacao.EhListadoNaTurma());
        Assert.True(((int)situacao).EhListadoNaTurma());
    }

    [Theory]
    [InlineData(SituacaoMatriculaAluno.Desistente)]
    [InlineData(SituacaoMatriculaAluno.Transferido)]
    [InlineData(SituacaoMatriculaAluno.SemContinuidade)]
    [InlineData((SituacaoMatriculaAluno)99)]
    public void EhListadoNaTurma_DeveRetornarFalse_ParaSituacoesNaoListadas(SituacaoMatriculaAluno situacao)
    {
        Assert.False(situacao.EhListadoNaTurma());
        Assert.False(((int)situacao).EhListadoNaTurma());
    }
}

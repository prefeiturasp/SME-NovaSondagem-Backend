using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SME.Sondagem.Dados.Migrations
{
    public partial class IndicesRelatorioConsolidadoRespostaAluno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                @"CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_resposta_aluno_consolidado
                  ON resposta_aluno (ano_letivo, modalidade_id, dre_id, ue_id, bimestre_id)
                  WHERE excluido = false;",
                suppressTransaction: true);

            migrationBuilder.Sql(
                @"CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_resposta_aluno_turma_ano
                  ON resposta_aluno (turma_id, ano_letivo)
                  WHERE excluido = false;",
                suppressTransaction: true);

            migrationBuilder.Sql(
                @"CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_resposta_aluno_questao_filtros
                  ON resposta_aluno (questao_id, ano_letivo, modalidade_id, ano_turma)
                  WHERE excluido = false;",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS ix_resposta_aluno_consolidado;", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS ix_resposta_aluno_turma_ano;", suppressTransaction: true);
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS ix_resposta_aluno_questao_filtros;", suppressTransaction: true);
        }
    }
}

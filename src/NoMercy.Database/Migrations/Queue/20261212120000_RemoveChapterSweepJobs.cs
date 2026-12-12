using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations.Queue
{
    /// <inheritdoc />
    public partial class RemoveChapterSweepJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM CronJobs WHERE JobType = 'chapter-segment-sweep'");

            migrationBuilder.Sql(
                "DELETE FROM QueueJobs WHERE Payload LIKE '%NoMercy.MediaProcessing.Jobs.SegmentJobs.AnalysisChaptersJob,%'");

            migrationBuilder.Sql(
                "DELETE FROM FailedJobs WHERE Payload LIKE '%NoMercy.MediaProcessing.Jobs.SegmentJobs.AnalysisChaptersJob,%'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to put back: the removed jobs are no longer part of the server.
        }
    }
}

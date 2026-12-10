using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceTypedCapabilities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AudioChannels",
                table: "Devices",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AudioCodecs",
                table: "Devices",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "CastTarget",
                table: "Devices",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Hdr",
                table: "Devices",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Input",
                table: "Devices",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Devices",
                type: "TEXT",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kinds",
                table: "Devices",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastSeen",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Screen",
                table: "Devices",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VideoCodecs",
                table: "Devices",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "VideoMaxHeight",
                table: "Devices",
                type: "INTEGER",
                nullable: true);

            // Read the old Type once; Type, LanIp and LanPort stay one release for old clients.
            migrationBuilder.Sql(
                """
                UPDATE Devices SET
                    Kind = CASE lower(Type) WHEN 'mobile' THEN 'phone' WHEN 'android' THEN 'phone' WHEN 'ios' THEN 'phone' ELSE lower(Type) END,
                    Kinds = CASE lower(Type) WHEN 'speaker' THEN '["music"]' ELSE '["music","video"]' END;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AudioChannels",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "AudioCodecs",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "CastTarget",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Hdr",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Input",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Kinds",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "LastSeen",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Screen",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "VideoCodecs",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "VideoMaxHeight",
                table: "Devices");
        }
    }
}

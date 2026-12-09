from pathlib import Path
import json

ROOT = Path(__file__).resolve().parents[1]


def test_frontend_and_backend_are_separate():
    frontend = ROOT / 'Frontend' / 'MDMS.Web' / 'MDMS.Web.csproj'
    backend = ROOT / 'Backend' / 'MDMS.API' / 'MDMS.API.csproj'
    assert frontend.exists() and backend.exists()
    assert 'MDMS.Infrastructure' not in frontend.read_text(encoding='utf-8')
    assert 'net10.0' in frontend.read_text(encoding='utf-8')
    assert 'net10.0' in backend.read_text(encoding='utf-8')


def test_backend_uses_npgsql_and_no_committed_credentials():
    infra = (ROOT / 'Backend' / 'MDMS.Infrastructure' / 'MDMS.Infrastructure.csproj').read_text(encoding='utf-8-sig')
    assert 'Npgsql.EntityFrameworkCore.PostgreSQL' in infra
    assert 'Microsoft.AspNetCore.Identity.EntityFrameworkCore' in infra
    settings = json.loads((ROOT / 'Backend' / 'MDMS.API' / 'appsettings.json').read_text(encoding='utf-8'))
    assert settings['ConnectionStrings']['DefaultConnection'] == ''


def test_neon_environment_fallback_exists():
    program = (ROOT / 'Backend' / 'MDMS.API' / 'Program.cs').read_text(encoding='utf-8')
    assert 'NEON_DATABASE_CONNECTION_STRING' in program
    assert 'AddJwtBearer' in program
    assert 'AddIdentity' in program


def test_phase2_status_documented():
    status = (ROOT / 'IMPLEMENTATION_STATUS.md').read_text(encoding='utf-8')
    assert 'ASP.NET Core Identity' in status
    assert 'Neon PostgreSQL' in status


if __name__ == '__main__':
    test_frontend_and_backend_are_separate()
    test_backend_uses_npgsql_and_no_committed_credentials()
    test_neon_environment_fallback_exists()
    test_phase2_status_documented()
    print('All 4 structural checks passed.')

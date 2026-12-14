package main

import (
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
)

const (
	testBranch      = "feat/physics-codex"
	testLog         = "SYNC_LOG.md"
	initialLog      = "# Histórico anterior\n"
	initialContract = "# Contrato da equipe\n"
)

func fixtureGit(t *testing.T, args ...string) {
	t.Helper()
	if out, err := exec.Command("git", args...).CombinedOutput(); err != nil {
		t.Fatalf("git %v: %v\n%s", args, err, out)
	}
}

func fixtureFile(t *testing.T, name, contents string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(name), 0755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(name, []byte(contents), 0644); err != nil {
		t.Fatal(err)
	}
}

func readFixture(t *testing.T, name string) string {
	t.Helper()
	b, err := os.ReadFile(name)
	if err != nil {
		t.Fatal(err)
	}
	return string(b)
}

// Não executar em paralelo. O CLI lê o diretório de trabalho do processo.
func fixtureRepo(t *testing.T, branch string) {
	t.Helper()
	// Um hook Git pode ter exportado o índice e a árvore do repositório real.
	for _, entry := range os.Environ() {
		if key, _, _ := strings.Cut(entry, "="); strings.HasPrefix(key, "GIT_") {
			t.Setenv(key, "")
			if err := os.Unsetenv(key); err != nil {
				t.Fatal(err)
			}
		}
	}
	t.Setenv("GIT_CONFIG_NOSYSTEM", "1")
	t.Setenv("GIT_CONFIG_GLOBAL", os.DevNull)
	t.Chdir(t.TempDir())
	fixtureGit(t, "init", "-q", "-b", branch)
	fixtureFile(t, "ARCHITECTURE_CONTRACT.md", initialContract)
	fixtureFile(t, testLog, initialLog)
	fixtureFile(t, "src/Core/base.cs", "base\n")
	fixtureGit(t, "add", ".")
	fixtureGit(t, "-c", "user.name=Teste", "-c", "user.email=teste@example.org", "commit", "-qm", "Base")
}

func mustRun(t *testing.T, args ...string) {
	t.Helper()
	if err := run(args); err != nil {
		t.Fatalf("%v: %v", args, err)
	}
}

func expectRejection(t *testing.T, args ...string) {
	t.Helper()
	if err := run(args); err == nil {
		t.Fatalf("%v deveria ter sido rejeitado", args)
	}
}

func fixtureMilestone(first, second string) []string {
	return []string{"registrar", "--marco", "Revisão do módulo", "--testes", "7 aprovações",
		"--" + first, "receber parâmetros", "--" + second, "confirmar integração"}
}

func TestIniciarExibeOsDoisDocumentos(t *testing.T) {
	fixtureRepo(t, testBranch)
	out, err := os.CreateTemp(t.TempDir(), "saida")
	if err != nil {
		t.Fatal(err)
	}
	stdout := os.Stdout
	os.Stdout = out
	defer func() { os.Stdout = stdout }()
	err = run([]string{"iniciar"})
	if closeErr := out.Close(); closeErr != nil {
		t.Fatal(closeErr)
	}
	if err != nil {
		t.Fatal(err)
	}
	docs := readFixture(t, out.Name())
	if !strings.Contains(docs, strings.TrimSpace(initialContract)) || !strings.Contains(docs, strings.TrimSpace(initialLog)) {
		t.Fatalf("documentos ausentes em %q", docs)
	}
}

func TestMarcoPorEquipe(t *testing.T) {
	for _, tc := range []struct {
		branch, first, second string
		paths                 []string
	}{
		{"feat/core-gemini", "codex", "claude", []string{
			"src/Core/ação rápida.cs", "src/Career/a.cs", "src/ModularDownload/a.cs", "src/EconomySocial/a.cs",
			"src/Mods/a.cs", "src/TrophiesCollection/a.cs", "src/StorePremium/a.cs", "src/NetworkReady/a.cs",
			"data/seasons/1950.json", "data/seasons/2026.json", "data/calendars/a.json", "build/a.sh"}},
		{"feat/art-ui-claude", "gemini", "codex", []string{
			"assets/models_3d/f1/edição especial.txt", "assets/models_3d/collection_cars/a.txt", "assets/tracks_3d/a.txt",
			"assets/textures/a.txt", "assets/characters/a.txt", "assets/helmets_store/a.txt", "assets/mod_templates/a.txt",
			"ui/screens/a.txt", "ui/hud/a.txt", "ui/themes/a.txt"}},
		{testBranch, "gemini", "claude", []string{
			"src/Physics/força máxima.cs", "src/AI_Collision/a.cs", "src/Assists/a.cs",
			"src/InputMobile/a.cs", "src/Streaming/a.cs", "tests/a.cs"}},
	} {
		t.Run(tc.branch, func(t *testing.T) {
			fixtureRepo(t, tc.branch)
			mustRun(t, "iniciar")
			for _, p := range tc.paths {
				fixtureFile(t, p, "teste\n")
			}
			fixtureGit(t, "add", ".")
			args := fixtureMilestone(tc.first, tc.second)
			mustRun(t, args...)
			log := readFixture(t, testLog)
			if !strings.HasPrefix(log, initialLog) {
				t.Fatal("registro anterior alterado")
			}
			for _, value := range append(tc.paths, args[2], args[4], args[6], args[8]) {
				if !strings.Contains(log, value) {
					t.Errorf("registro sem %q", value)
				}
			}
			expectRejection(t, "verificar")
			fixtureGit(t, "add", testLog)
			mustRun(t, "verificar")
		})
	}
}

func TestLimitesDaEquipe(t *testing.T) {
	for _, path := range []string{"src/PhysicsExtra/a.cs", "src/F1SimCore.Physics/a.cs", "src/Core/base.cs", "ui/hud/a.txt", "fora.txt", "renomear"} {
		t.Run(path, func(t *testing.T) {
			fixtureRepo(t, testBranch)
			if path == "renomear" {
				fixtureFile(t, "src/Physics/a.cs", "teste\n")
				fixtureGit(t, "mv", "src/Core/base.cs", "src/Physics/base.cs")
			} else {
				fixtureFile(t, path, "alteração\n")
			}
			fixtureGit(t, "add", ".")
			expectRejection(t, fixtureMilestone("gemini", "claude")...)
			if readFixture(t, testLog) != initialLog {
				t.Fatal("o registro mudou após a rejeição")
			}
		})
	}
}

func TestDocumentosEBranchObrigatorios(t *testing.T) {
	for _, doc := range []string{"ARCHITECTURE_CONTRACT.md", testLog} {
		t.Run(doc, func(t *testing.T) {
			fixtureRepo(t, testBranch)
			if err := os.Remove(doc); err != nil {
				t.Fatal(err)
			}
			expectRejection(t, "iniciar")
		})
	}
	t.Run("main", func(t *testing.T) {
		fixtureRepo(t, "main")
		expectRejection(t, "iniciar")
	})
}

func TestRegistroDesatualizadoOuReescrito(t *testing.T) {
	fixtureRepo(t, testBranch)
	fixtureFile(t, "tests/a.cs", "teste\n")
	fixtureGit(t, "add", "tests/a.cs")
	expectRejection(t, "registrar", "--marco", "Física", "--testes", "ok", "--gemini", "nenhuma")
	mustRun(t, fixtureMilestone("gemini", "claude")...)
	log := readFixture(t, testLog)
	fixtureFile(t, testLog, strings.Replace(log, initialLog, "# Histórico apagado\n", 1))
	fixtureGit(t, "add", testLog)
	expectRejection(t, "verificar")
	fixtureFile(t, testLog, log)
	fixtureGit(t, "add", testLog)
	fixtureFile(t, "src/Core/base.cs", "mudança local fora do índice\n")
	mustRun(t, "verificar")
	fixtureFile(t, "tests/b.cs", "segundo teste\n")
	fixtureGit(t, "add", "tests/b.cs")
	expectRejection(t, "verificar")
}

func TestExclusaoEAlteracaoComCRLF(t *testing.T) {
	fixtureRepo(t, "feat/core-gemini")
	fixtureGit(t, "config", "core.autocrlf", "true")
	fixtureFile(t, "src/Core/pista.cs", "base\n")
	fixtureGit(t, "add", "src/Core/pista.cs")
	fixtureCommit(t)
	fixtureFile(t, testLog, strings.ReplaceAll(initialLog, "\n", "\r\n"))
	fixtureGit(t, "rm", "src/Core/base.cs")
	fixtureFile(t, "src/Core/pista.cs", "mudança\n")
	fixtureGit(t, "add", "src/Core/pista.cs")
	mustRun(t, fixtureMilestone("claude", "codex")...)
	log := readFixture(t, testLog)
	for _, want := range []string{"Removido — \x60src/Core/base.cs\x60", "Alterado — \x60src/Core/pista.cs\x60", "\r\n## "} {
		if !strings.Contains(log, want) {
			t.Error("ausente", want)
		}
	}
	fixtureGit(t, "add", testLog)
	mustRun(t, "verificar")
}

func TestRegistroProtegeEdicaoLocal(t *testing.T) {
	fixtureRepo(t, testBranch)
	fixtureFile(t, "tests/exemplo.txt", "ok\n")
	fixtureGit(t, "add", "tests")
	local := initialLog + "Novo marco de outra equipe\n"
	fixtureFile(t, testLog, local)
	expectRejection(t, fixtureMilestone("gemini", "claude")...)
	if readFixture(t, testLog) != local {
		t.Fatal("uma edição local foi sobrescrita")
	}
}

func TestImpedeExportacaoSemMarco(t *testing.T) {
	fixtureRepo(t, testBranch)
	fixtureFile(t, "tests/sem-log.txt", "sem registro\n")
	fixtureGit(t, "add", "tests")
	fixtureCommit(t)
	dir := t.TempDir()
	expectRejection(t, "pacote", "--destino", dir)
	if files, err := os.ReadDir(dir); err != nil || len(files) > 0 {
		t.Fatalf("pasta inesperada %v %v", files, err)
	}
}

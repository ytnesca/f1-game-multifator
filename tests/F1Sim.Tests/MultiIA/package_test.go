package main

import (
	"archive/zip"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
)

func fixtureCommit(t *testing.T) {
	t.Helper()
	fixtureGit(t, "-c", "user.name=Teste", "-c", "user.email=teste@example.org", "commit", "-qm", "Marco")
}

func checkZip(t *testing.T, dir string) string {
	t.Helper()
	names, err := filepath.Glob(filepath.Join(dir, "F1Sim-*.zip"))
	if err != nil || len(names) != 1 {
		t.Fatalf("esperado um pacote em %q • %v", dir, err)
	}
	z, err := zip.OpenReader(names[0])
	if err != nil {
		t.Fatal(err)
	}
	defer z.Close()
	if len(z.File) != 4 {
		t.Errorf("conteúdo inesperado no ZIP: %d entradas", len(z.File))
	}
	var patch string
	for _, name := range []string{contract, logFile, "LEIA-ME.txt", "marco.patch"} {
		f, err := z.Open(name)
		if err != nil {
			t.Fatal(err)
		}
		data, err := io.ReadAll(f)
		f.Close()
		if err != nil || len(data) == 0 {
			t.Fatalf("entrada inválida %q • %v", name, err)
		}
		if name == "marco.patch" {
			patch = string(data)
		}
		if strings.Contains(string(data), "PRIVADO") {
			t.Errorf("alteração local incluída em %s", name)
		}
	}
	return patch
}

func TestPacoteUsaApenasCommitEPermiteReaplicar(t *testing.T) {
	fixtureRepo(t, testBranch)
	dir := filepath.Join(t.TempDir(), "Meu Drive")
	if err := os.Mkdir(dir, 0700); err != nil {
		t.Fatal(err)
	}
	fixtureFile(t, "tests/telemetria.bin", "teste\x00binário\n")
	fixtureGit(t, "add", "tests")
	mustRun(t, fixtureMilestone("gemini", "claude")...)
	fixtureGit(t, "add", logFile)
	mustRun(t, "verificar")
	fixtureCommit(t)
	fixtureFile(t, "tests/telemetria.bin", "PRIVADO")
	fixtureFile(t, logFile, "PRIVADO")
	fixtureGit(t, "add", "tests", logFile)
	mustRun(t, "pacote", "--destino", dir)
	expectRejection(t, "pacote", "--destino", dir)
	patch := checkZip(t, dir)
	patchPath := filepath.Join(dir, "marco.patch")
	fixtureFile(t, patchPath, patch)
	// Restauração em índice isolado do commit pai, sem alterar o checkout.
	t.Setenv("GIT_INDEX_FILE", filepath.Join(t.TempDir(), "index"))
	fixtureGit(t, "read-tree", "HEAD^")
	fixtureGit(t, "apply", "--cached", patchPath)
	fixtureGit(t, "diff", "--cached", "--exit-code", "HEAD")
}

func TestPonteiroLFS(t *testing.T) {
	fixtureRepo(t, "feat/art-ui-claude")
	if err := exec.Command("git", "lfs", "version").Run(); err != nil {
		t.Skip("requer Git LFS")
	}
	fixtureFile(t, ".gitattributes", "*.glb filter=lfs diff=lfs merge=lfs -text\n")
	fixtureGit(t, "add", ".gitattributes")
	fixtureCommit(t)
	path := "assets/models_3d/f1/modelo.glb"
	fixtureFile(t, path, "MÍDIA DE TESTE")
	fixtureGit(t, "add", path)
	args := fixtureMilestone("codex", "gemini")
	expectRejection(t, args...)
	fixtureGit(t, "lfs", "install", "--local", "--skip-repo")
	fixtureGit(t, "add", "--renormalize", path)
	mustRun(t, args...)
	fixtureGit(t, "add", logFile)
	mustRun(t, "verificar")
	fixtureCommit(t)
	fixtureGit(t, "lfs", "fsck", "--pointers", "HEAD")
	dir := t.TempDir()
	mustRun(t, "pacote", "--destino", dir)
	patch := checkZip(t, dir)
	if !strings.Contains(patch, "oid sha256:") || strings.Contains(patch, "MÍDIA DE TESTE") {
		t.Fatal("o patch deve conter o ponteiro LFS")
	}
}

func TestMudancaNoMesmoCaminhoInvalidaRegistro(t *testing.T) {
	fixtureRepo(t, testBranch)
	path := "tests/dados.txt"
	fixtureFile(t, path, "versão A")
	fixtureGit(t, "add", path)
	args := fixtureMilestone("gemini", "claude")
	mustRun(t, args...)
	expectRejection(t, args...)
	fixtureGit(t, "add", logFile)
	fixtureFile(t, path, "versão B")
	fixtureGit(t, "add", path)
	expectRejection(t, "verificar")
}

func TestAnoForaDoIntervalo(t *testing.T) {
	for _, year := range []string{"1949", "2027"} {
		t.Run(year, func(t *testing.T) {
			fixtureRepo(t, "feat/core-gemini")
			fixtureFile(t, "data/seasons/"+year+".json", "{}\n")
			fixtureGit(t, "add", "data")
			expectRejection(t, fixtureMilestone("claude", "codex")...)
		})
	}
}

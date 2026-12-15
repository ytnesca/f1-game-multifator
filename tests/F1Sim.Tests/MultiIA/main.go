// Comandos locais do protocolo de trabalho do F1Sim.
package main

import (
	"bufio"
	"bytes"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
)

const (
	contract = "ARCHITECTURE_CONTRACT.md"
	logFile  = "SYNC_LOG.md"
)

type team struct {
	id, name string
	roots    []string
}

var teams = map[string]team{
	"feat/core-gemini": {"gemini", "Gemini Carbon High (Antigravity)", []string{
		"src/Core/", "src/Career/", "src/ModularDownload/", "src/EconomySocial/",
		"src/Mods/", "src/TrophiesCollection/", "src/StorePremium/", "src/NetworkReady/",
		"data/seasons/", "data/calendars/", "data/climates.json", "build/", "schemas/",
		".gitattributes", "F1Simulator1950To2026.sln", contract,
	}},
	"feat/art-ui-claude": {"claude", "Claude High (Google Flow e Blender)", []string{
		"assets/models_3d/f1/", "assets/models_3d/collection_cars/", "assets/tracks_3d/",
		"assets/textures/", "assets/characters/", "assets/helmets_store/", "assets/mod_templates/",
		"ui/screens/", "ui/hud/", "ui/themes/",
		"src/F1Sim.GodotClient/Scenes/", "src/F1Sim.GodotClient/Shaders/",
		"src/F1Sim.GodotClient/Scripts/ProceduralCarMeshGenerator.cs",
		"src/F1Sim.GodotClient/Scripts/GodotTrackAndLutBuilder3D.cs",
	}},
	"feat/physics-codex": {"codex", "Codex Astra Ultra", []string{
		"src/Physics/", "src/AI_Collision/", "src/Assists/", "src/InputMobile/", "src/Streaming/", "tests/",
		"src/F1SimCore.Physics/",
		"src/F1Sim.GodotClient/Scripts/TrackTouchOverlay.cs",
		"src/F1Sim.GodotClient/Scripts/MultiSchemeInputAndCameraDirector.cs",
		"src/F1Sim.GodotClient/Scripts/AdaptiveFrameGovernor.cs",
		"src/F1Sim.GodotClient/Scripts/DualHudAndModalsPtBr.Driving.cs",
		"src/F1Sim.GodotClient/Scripts/DualHudAndModalsPtBr.Seasons.cs",
		"src/F1Sim.GodotClient/Scripts/SimulationBootstrap.Seasons.cs",
	}},
}

const usage = `F1Sim • Protocolo multi-IA
Execute na cópia Git do projeto. Use textos entre aspas.

  multi-ia iniciar
  multi-ia abrir    (pergunta pela pasta do projeto)
  multi-ia registrar --marco "Título" --testes "Resultado" --gemini "Dependência" --claude "Dependência"
  multi-ia verificar
  multi-ia pacote --destino "Pasta local ou sincronizada com o Drive"

Em registrar, informe os dois outros responsáveis entre --gemini, --claude e --codex.
Prepare os arquivos com git add antes de registrar. Depois, revise o registro,
execute git add SYNC_LOG.md e use verificar antes de git commit.
Pacote exporta o último marco já confirmado na branch atual.`

func main() {
	if err := run(os.Args[1:]); err != nil {
		fmt.Fprintln(os.Stderr, "Erro:", err)
		os.Exit(1)
	}
}

type repo struct {
	dir, branch, head string
	team
	architecture, log []byte
	logComparison     *logComparison
}

func (r repo) git(args ...string) ([]byte, error) {
	cmd := exec.Command("git", args...)
	cmd.Dir = r.dir
	out, err := cmd.Output()
	var exit *exec.ExitError
	if errors.As(err, &exit) {
		return nil, fmt.Errorf("git %s: %w • %s", args[0], err, bytes.TrimSpace(exit.Stderr))
	}
	if err == nil && r.logComparison != nil && len(args) == 2 && args[0] == "show" {
		out = r.logComparison.forValidation(args[1], out)
	}
	return out, err
}

func (r repo) read(name string) ([]byte, error) {
	path := filepath.Join(r.dir, name)
	info, err := os.Lstat(path)
	if err != nil {
		return nil, err
	}
	if !info.Mode().IsRegular() {
		return nil, fmt.Errorf("%s precisa ser arquivo comum", name)
	}
	b, err := os.ReadFile(path)
	if err == nil && len(bytes.TrimSpace(b)) == 0 {
		err = fmt.Errorf("%s está vazio", name)
	}
	return b, err
}

func openRepo(dirName string) (repo, error) {
	r := repo{dir: dirName}
	dir, err := r.git("rev-parse", "--show-toplevel")
	if err != nil {
		return r, fmt.Errorf("abra a cópia do projeto com o Git instalado • %w", err)
	}
	r.dir = strings.TrimRight(string(dir), "\r\n")
	if r.architecture, err = r.read(contract); err != nil {
		return r, err
	}
	if r.log, err = r.read(logFile); err != nil {
		return r, err
	}
	ref, err := r.git("symbolic-ref", "--quiet", "--short", "HEAD")
	if err != nil {
		return r, errors.New("selecione a branch de trabalho antes de continuar")
	}
	r.branch = strings.TrimSpace(string(ref))
	t, found := teams[r.branch]
	if !found {
		return r, fmt.Errorf("branch %q fora do protocolo • use feat/core-gemini, feat/art-ui-claude ou feat/physics-codex", r.branch)
	}
	r.team = t
	head, err := r.git("rev-parse", "--verify", "HEAD")
	r.head = strings.TrimSpace(string(head))
	return r, err
}

func run(args []string) error {
	if len(args) == 0 || args[0] == "--help" || args[0] == "ajuda" {
		fmt.Println(usage)
		return nil
	}
	var folder string
	if len(args) == 1 && args[0] == "abrir" {
		fmt.Print("Cole o caminho da pasta do jogo com Git e pressione Enter > ")
		input := bufio.NewScanner(os.Stdin)
		if input.Scan() {
			folder = strings.Trim(strings.TrimSpace(input.Text()), "\"")
		}
		if folder == "" {
			return errors.New("informe a pasta do projeto")
		}
		args = []string{"iniciar"}
	}
	r, err := openRepo(folder)
	if err != nil {
		return err
	}
	switch args[0] {
	case "iniciar":
		if len(args) != 1 {
			return errors.New(usage)
		}
		fmt.Printf("=== %s ===\n%s\n=== %s ===\n%s\n", contract, r.architecture, logFile, r.log)
		fmt.Printf("%s • %s • %.12s\nPastas e arquivos desta branch\n  %s\n", r.name, r.branch, r.head, strings.Join(r.roots, "\n  "))
		if lfs, err := r.git("lfs", "version"); err == nil {
			fmt.Printf("%s", lfs)
		} else {
			fmt.Println("Git LFS indisponível. Instale-o antes de preparar arquivos que usam LFS.")
		}
		fmt.Println("Leia os dois documentos acima antes de editar. O registro compartilhado fica em SYNC_LOG.md.")
		return nil
	case "registrar":
		return r.register(args[1:])
	case "verificar":
		if len(args) != 1 {
			return errors.New(usage)
		}
		if err := r.validate(false); err != nil {
			return err
		}
		fmt.Printf("OK • %s • arquivos preparados e registro do marco conferidos.\n", r.branch)
		return nil
	case "pacote":
		if len(args) != 3 || args[1] != "--destino" || args[2] == "" {
			return errors.New(usage)
		}
		return r.export(args[2])
	default:
		return errors.New(usage)
	}
}

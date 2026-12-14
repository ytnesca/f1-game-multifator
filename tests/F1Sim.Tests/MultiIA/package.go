package main

import (
	"archive/zip"
	"crypto/sha256"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
)

func (r repo) export(dir string) error {
	if err := r.validate(true); err != nil {
		return err
	}
	name := fmt.Sprintf("F1Sim-%s-%.12s.zip", r.id, r.head)
	path, err := filepath.Abs(filepath.Join(dir, name))
	if err != nil {
		return err
	}
	file, err := os.OpenFile(path, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	if err != nil {
		return err
	}

	digest := sha256.New()
	archive := zip.NewWriter(io.MultiWriter(file, digest))
	err = r.writeSnapshot(archive)
	if closeErr := archive.Close(); err == nil {
		err = closeErr
	}
	if closeErr := file.Close(); err == nil {
		err = closeErr
	}
	if err != nil {
		// Apenas o arquivo incompleto criado com O_EXCL por esta chamada.
		os.Remove(path)
		return err
	}
	fmt.Printf("Pacote local do commit %s\n%s\nSHA-256 %x\n", r.head, path, digest.Sum(nil))
	fmt.Println("Em pasta do Google Drive, confira a conclusão da sincronização no cliente.")
	return nil
}

func (r repo) writeSnapshot(archive *zip.Writer) error {
	for _, name := range []string{contract, logFile} {
		data, err := r.git("show", r.head+":"+name)
		if err != nil {
			return err
		}
		out, err := archive.Create(name)
		if err != nil {
			return err
		}
		if _, err := out.Write(data); err != nil {
			return err
		}
	}
	info, err := archive.Create("LEIA-ME.txt")
	if err != nil {
		return err
	}
	_, err = fmt.Fprintf(info, `F1Sim • %s
Branch %s
Commit %s

Leia ARCHITECTURE_CONTRACT.md e SYNC_LOG.md antes de editar.
O arquivo marco.patch contém a diferença para o commit pai, incluindo o registro.
Confira o commit no GitHub depois do push. Prefira obter os arquivos pela branch.
Para verificar a diferença em outra cópia limpa do commit pai, use
git apply --check marco.patch
Para aplicar nessa cópia, use git apply --index marco.patch.

Arquivos sob Git LFS são representados por ponteiros no patch.
Para baixar os dados, acesse a branch publicada e execute git lfs pull.
O ZIP cobre um único marco e depende da base Git do jogo.
`, r.name, r.branch, r.head)
	if err != nil {
		return err
	}
	out, err := archive.Create("marco.patch")
	if err != nil {
		return err
	}
	// O patch usa blobs Git. Evita duplicar os arquivos de mídia armazenados no LFS.
	cmd := exec.Command("git", "diff", "--binary", "--full-index", "--no-color", "--no-ext-diff", "--no-textconv",
		"--no-renames", "--src-prefix=a/", "--dst-prefix=b/", r.head+"^", r.head, "--")
	cmd.Dir, cmd.Stdout, cmd.Stderr = r.dir, out, os.Stderr
	return cmd.Run()
}

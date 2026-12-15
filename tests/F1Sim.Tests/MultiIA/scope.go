package main

import (
	"bytes"
	"crypto/sha256"
	"errors"
	"fmt"
	"io/fs"
	"os/exec"
	"strconv"
	"strings"
	"unicode"
)

type change struct {
	path, status, oid string
}

type milestone struct {
	base   string
	files  []change
	hasLog bool
	digest string
}

func (t team) allows(path string) bool {
	// O Git usa "/" em todos os sistemas. Rejeite componentes ambíguos antes
	// de comparar permissões, sem normalizar um caminho em outro.
	if !fs.ValidPath(path) || strings.IndexFunc(path, unicode.IsControl) >= 0 ||
		strings.ContainsAny(path, "\\:\x60") {
		return false
	}
	for _, root := range t.roots {
		if path == root {
			return true
		}
		if !strings.HasSuffix(root, "/") || !strings.HasPrefix(path, root) {
			continue
		}
		if root == "data/seasons/" || root == "data/calendars/" {
			name := strings.TrimPrefix(path, root)
			year, ok := strings.CutSuffix(name, ".json")
			if !ok || len(year) != 4 {
				return false
			}
			n, err := strconv.Atoi(year)
			return err == nil && n >= 1950 && n <= 2026
		}
		return true
	}
	return false
}

// O registro novo pode vir logo após o título quando outra equipe já usou
// o fim do arquivo. Só a comparação vê o formato de acréscimo esperado pelo
// validador. A cópia exportada e o patch preservam os bytes do commit.
type logComparison struct {
	base, next string
	history    []byte
}

func (c *logComparison) forValidation(ref string, data []byte) []byte {
	if ref == c.base {
		c.history = data
		return data
	}
	if ref != c.next || c.history == nil {
		return data
	}
	old, current := lf(c.history), lf(data)
	if strings.HasPrefix(current, old) {
		return data
	}
	title, history, ok := strings.Cut(old, "\n")
	if !ok || !strings.HasPrefix(title, "# ") || !strings.HasPrefix(history, "\n## ") {
		return data
	}
	// O título, todo o histórico e sua ordem precisam permanecer intactos.
	block, ok := strings.CutPrefix(current, title+"\n\n")
	if !ok {
		return data
	}
	entry, ok := strings.CutSuffix(block, history)
	if !ok {
		return data
	}
	return []byte(old + "\n\n" + entry)
}

// A preparação compara o índice com HEAD. A exportação compara dois commits
// fixos, sem incorporar edições locais posteriores ou o índice atual.
func (r *repo) changes(committed bool) (milestone, error) {
	m := milestone{base: r.head}
	args := []string{"diff", "--raw", "-z", "--no-abbrev", "--no-renames", "--no-ext-diff", "--ignore-submodules=none"}
	if committed {
		rev, err := r.git("rev-list", "--parents", "-n", "1", r.head)
		if err != nil {
			return m, err
		}
		parents := strings.Fields(string(rev))
		if len(parents) != 2 {
			return m, errors.New("o pacote requer um commit de marco com exatamente um pai")
		}
		m.base = parents[1]
		args = append(args, m.base, r.head)
	} else {
		args = append(args, "--cached", m.base)
	}
	data, err := r.git(append(args, "--")...)
	if err != nil {
		return m, err
	}

	// Sem detecção de renomeações. A exclusão e a criação devem pertencer à equipe.
	h := sha256.New()
	fmt.Fprintf(h, "%s\x00%s\x00", r.branch, m.base)
	for len(data) > 0 {
		raw, rest, ok := bytes.Cut(data, []byte{0})
		name, tail, hasName := bytes.Cut(rest, []byte{0})
		fields := strings.Fields(string(raw))
		if !ok || !hasName || len(fields) != 5 {
			return m, errors.New("saída inesperada do Git")
		}
		data = tail
		c := change{string(name), fields[4], fields[3]}
		if c.path == logFile {
			if c.status != "M" || fields[0] != ":"+fields[1] || fields[1] != "100644" {
				return m, errors.New("preserve SYNC_LOG.md como arquivo de texto e acrescente apenas o marco")
			}
			m.hasLog = true
			continue
		}
		if !r.allows(c.path) {
			return m, fmt.Errorf("%q fora dos caminhos permitidos em %s", c.path, r.branch)
		}
		if c.status != "D" && ((c.status != "A" && c.status != "M") || (fields[1] != "100644" && fields[1] != "100755")) {
			return m, fmt.Errorf("resolva o conflito ou verifique o tipo de arquivo de %q", c.path)
		}
		fmt.Fprintf(h, "%s\x00%s\x00", raw, name)
		m.files = append(m.files, c)
	}
	if len(m.files) == 0 {
		return m, errors.New("nenhuma alteração de projeto para o marco")
	}
	// register e validate usam cópias de repo. A comparação fica restrita a
	// essas leituras do histórico, sem afetar writeSnapshot.
	if m.hasLog {
		next := ":" + logFile
		if committed {
			next = r.head + next
		}
		r.logComparison = &logComparison{base: m.base + ":" + logFile, next: next}
	}
	m.digest = fmt.Sprintf("%x", h.Sum(nil))
	return m, r.checkLFS(m.files, committed)
}

// Pergunte ao Git pelo filtro efetivo. Apenas ponteiros são lidos, nunca o
// conteúdo grande da árvore de trabalho ou de um servidor LFS.
func (r repo) checkLFS(files []change, committed bool) error {
	source := "--cached"
	if committed {
		source = "--source=" + r.head
	}
	var paths bytes.Buffer
	objects := make(map[string]string)
	for _, c := range files {
		if c.status == "D" {
			continue
		}
		paths.WriteString(c.path)
		paths.WriteByte(0)
		objects[c.path] = c.oid
	}
	if len(objects) == 0 {
		return nil
	}
	cmd := exec.Command("git", "check-attr", source, "-z", "--stdin", "filter")
	cmd.Dir, cmd.Stdin = r.dir, &paths
	out, err := cmd.Output()
	if err != nil {
		return fmt.Errorf("git check-attr falhou • use Git 2.42 ou superior • %w", err)
	}
	attrs := strings.Split(string(out), "\x00")
	if len(attrs) != 3*len(objects)+1 {
		return errors.New("resposta incompleta de git check-attr")
	}
	for i := 0; i < len(attrs)-1; i += 3 {
		if attrs[i+2] != "lfs" {
			continue
		}
		path := attrs[i]
		oid := objects[path]
		size, err := r.git("cat-file", "-s", oid)
		if err != nil {
			return err
		}
		n, err := strconv.Atoi(strings.TrimSpace(string(size)))
		if err != nil || n > 1024 {
			return fmt.Errorf("%q sem ponteiro Git LFS válido", path)
		}
		if n == 0 {
			continue
		} // O Git LFS mantém arquivos vazios como blobs vazios.
		blob, err := r.git("cat-file", "blob", oid)
		if err != nil {
			return err
		}
		check := exec.Command("git", "lfs", "pointer", "--check", "--strict", "--stdin")
		check.Dir, check.Stdin = r.dir, bytes.NewReader(blob)
		if err := check.Run(); err != nil {
			return fmt.Errorf("confira a instalação do Git LFS e o ponteiro de %q • %w", path, err)
		}
	}
	return nil
}

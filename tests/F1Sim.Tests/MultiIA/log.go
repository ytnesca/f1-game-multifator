package main

import (
	"bytes"
	"errors"
	"flag"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"time"
	"unicode"
)

func (r repo) labels() []string {
	fields := []string{"marco", "testes"}
	for _, id := range []string{"gemini", "claude", "codex"} {
		if id != r.id {
			fields = append(fields, id)
		}
	}
	return fields
}

func (r repo) prefixes() []string {
	names := map[string]string{"gemini": "Gemini", "claude": "Claude", "codex": "Codex"}
	fields := r.labels()
	return []string{
		"## ", "- Testes — ",
		"- Dependências para " + names[fields[2]] + " — ",
		"- Dependências para " + names[fields[3]] + " — ",
	}
}

func (r repo) fileList(m milestone) string {
	var list strings.Builder
	fmt.Fprintf(&list, "- Responsável — %s em %s\n- Arquivos do marco\n", r.name, quoteCode(r.branch))
	status := map[string]string{"A": "Criado", "M": "Alterado", "D": "Removido"}
	for _, c := range m.files {
		fmt.Fprintf(&list, "  - %s — %s\n", status[c.status], quoteCode(c.path))
	}
	fmt.Fprintf(&list, "  - Atualizado — %s\n\n<!-- multi-ia sha256 %s -->\n", quoteCode(logFile), m.digest)
	return list.String()
}

func quoteCode(s string) string { return "\x60" + s + "\x60" }

func lf(b []byte) string { return strings.ReplaceAll(string(b), "\r\n", "\n") }

func singleLine(v string) bool {
	return strings.TrimSpace(v) != "" && strings.IndexFunc(v, unicode.IsControl) == -1
}

const stamp = "2006-01-02 15:04 UTC — "

func (r repo) register(args []string) error {
	flags := flag.NewFlagSet("registrar", flag.ContinueOnError)
	fields := r.labels()
	values := make([]string, len(fields))
	for i, name := range fields {
		flags.StringVar(&values[i], name, "", "texto obrigatório, em uma linha")
	}
	if err := flags.Parse(args); err != nil {
		return err
	}
	if flags.NArg() > 0 {
		return errors.New("argumento inesperado • use aspas nos textos")
	}
	for i, v := range values {
		if !singleLine(v) {
			return fmt.Errorf("informe --%s em uma linha", fields[i])
		}
	}
	m, err := r.changes(false)
	if err != nil {
		return err
	}
	old, err := r.git("show", m.base+":"+logFile)
	if err != nil {
		return err
	}
	if m.hasLog || lf(old) != lf(r.log) {
		return errors.New("SYNC_LOG.md já contém alterações • revise o registro existente antes de acrescentar um marco")
	}

	values[0] = time.Now().UTC().Format(stamp) + values[0]
	var entry strings.Builder
	entry.WriteString("\n\n")
	for i, prefix := range r.prefixes() {
		fmt.Fprintln(&entry, prefix+values[i])
	}
	entry.WriteString(r.fileList(m))
	text := entry.String()
	if bytes.Contains(r.log, []byte("\r\n")) {
		text = strings.ReplaceAll(text, "\n", "\r\n")
	}
	f, err := os.OpenFile(filepath.Join(r.dir, logFile), os.O_WRONLY|os.O_APPEND, 0)
	if err != nil {
		return err
	}
	_, err = f.WriteString(text)
	closeErr := f.Close()
	if err != nil {
		return err
	}
	if closeErr != nil {
		return closeErr
	}
	fmt.Print(entry.String())
	fmt.Println("Revise o marco, execute git add SYNC_LOG.md e rode multi-ia verificar.")
	return nil
}

func (r repo) validate(committed bool) error {
	m, err := r.changes(committed)
	if err != nil {
		return err
	}
	if !m.hasLog {
		return errors.New("falta o registro do marco • use registrar e git add SYNC_LOG.md")
	}
	old, err := r.git("show", m.base+":"+logFile)
	if err != nil {
		return err
	}
	ref := ":"
	if committed {
		ref = r.head + ":"
	}
	next, err := r.git("show", ref+logFile)
	if err != nil {
		return err
	}
	tail, ok := strings.CutPrefix(lf(next), lf(old)+"\n\n")
	if !ok {
		return errors.New("preserve o histórico de SYNC_LOG.md e acrescente o marco com registrar")
	}
	for i, prefix := range r.prefixes() {
		var line string
		line, tail, ok = strings.Cut(tail, "\n")
		value, found := strings.CutPrefix(line, prefix)
		if !ok || !found || !singleLine(value) {
			return fmt.Errorf("campo ausente ou vazio em SYNC_LOG.md • %s", prefix)
		}
		if i == 0 {
			date, title, found := strings.Cut(value, " — ")
			if _, err := time.Parse("2006-01-02 15:04 UTC", date); err != nil || !found || !singleLine(title) {
				return errors.New("data ou título inválido em SYNC_LOG.md")
			}
		}
	}
	if tail != r.fileList(m) {
		return errors.New("registro desatualizado • confira os arquivos e gere novamente o marco")
	}
	return nil
}

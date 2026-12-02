export async function readCsv(file: File): Promise<Record<string, string>[]> {
  if (!file.name.toLowerCase().endsWith('.csv')) throw new Error('Selecciona un archivo .csv.');
  if (file.size > 2_000_000) throw new Error('El archivo debe pesar menos de 2 MB.');
  const text = (await file.text()).replace(/^\uFEFF/, '');
  const firstLine = text.split(/\r?\n/, 1)[0];
  const delimiter = firstLine.includes(';') ? ';' : ',';
  const rows: string[][] = [];
  let row: string[] = [], value = '', quoted = false, closed = false;
  function finishRow(): void {
    row.push(value);
    if (row.some(cell => cell.trim() !== '')) rows.push(row);
    row = [];
    value = '';
    closed = false;
  }
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (quoted) {
      if (char !== '"') value += char;
      else if (text[i + 1] === '"') { value += '"'; i++; }
      else { quoted = false; closed = true; }
    } else if (char === delimiter) {
      row.push(value); value = ''; closed = false;
    } else if (char === '\n' || char === '\r') {
      if (char === '\r' && text[i + 1] === '\n') i++;
      finishRow();
    } else if (char === '"' && !closed && !value) {
      quoted = true;
    } else if (closed || char === '"') {
      throw new Error('Hay comillas mal ubicadas en el CSV.');
    } else value += char;
  }
  if (quoted) throw new Error('Falta cerrar una celda entre comillas en el CSV.');
  finishRow();
  const headers = rows.shift()?.map(h => h.trim()) || [];
  if (!rows.length || !headers.length) throw new Error('El CSV necesita encabezados y al menos una fila.');
  if (headers.some(h => !h) || new Set(headers).size !== headers.length) {
    throw new Error('Hay encabezados vacíos o repetidos.');
  }
  return rows.map((cells, index) => {
    if (cells.length !== headers.length) throw new Error('Revisa el número de columnas en la fila ' + (index + 2) + '.');
    return Object.fromEntries(headers.map((key, idx) => [key, cells[idx]]));
  });
}

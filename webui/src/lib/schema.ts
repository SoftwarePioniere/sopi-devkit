/**
 * Minimaler OpenAPI-Schema-Leser für den Explorer: $ref auflösen, Beispiele aus dem Schema
 * erzeugen und Felder für die Formular-Hilfe auflisten. Bewusst klein gehalten — die Doku-Ansicht
 * macht Scalar, das Ausführen der Explorer.
 */

export type JsonSchema = Record<string, unknown>;

export type SchemaField = {
  name: string;
  type: string;
  required: boolean;
  description?: string;
  enumValues?: (string | number)[];
  depth: number;
};

export type OpenApiDoc = {
  info?: { title?: string; description?: string; version?: string };
  paths?: Record<string, unknown>;
  components?: { schemas?: Record<string, JsonSchema> };
  tags?: { name?: string; description?: string }[];
};

export function resolveRef(doc: OpenApiDoc | undefined, schema: unknown, depth = 0): JsonSchema | undefined {
  if (!schema || typeof schema !== "object" || depth > 10) return undefined;

  const node = schema as JsonSchema;
  const ref = node.$ref;

  if (typeof ref === "string" && ref.startsWith("#/")) {
    const target = ref
      .slice(2)
      .split("/")
      .reduce<unknown>((acc, part) => {
        if (acc && typeof acc === "object") {
          return (acc as Record<string, unknown>)[part.replace(/~1/g, "/").replace(/~0/g, "~")];
        }
        return undefined;
      }, doc as unknown);

    return resolveRef(doc, target, depth + 1);
  }

  return node;
}

/** Schema des Request-Bodys einer Operation (application/json, sonst der erste Inhalt). */
export function requestBodySchema(
  doc: OpenApiDoc | undefined,
  path: string,
  method: string
): { schema?: JsonSchema; contentType?: string; required: boolean } {
  const item = doc?.paths?.[path] as Record<string, unknown> | undefined;
  const operation = item?.[method.toLowerCase()] as Record<string, unknown> | undefined;
  const body = operation?.requestBody as Record<string, unknown> | undefined;

  if (!body || typeof body !== "object") return { required: false };

  const content = body.content as Record<string, { schema?: unknown }> | undefined;
  if (!content) return { required: false };

  const preferred = content["application/json"] ?? content[Object.keys(content)[0]];
  const contentType = content["application/json"] ? "application/json" : Object.keys(content)[0];

  return {
    schema: resolveRef(doc, preferred?.schema),
    contentType,
    required: body.required === true,
  };
}

const ZERO_UUID = "00000000-0000-0000-0000-000000000000";

function primitiveExample(format: string | undefined): string {
  switch (format) {
    case "date-time":
      return new Date().toISOString();
    case "date":
      return new Date().toISOString().slice(0, 10);
    case "email":
      return "dev@sopidemo.de";
    case "uuid":
      return ZERO_UUID;
    case "uri":
    case "url":
      return "https://example.invalid";
    default:
      return "";
  }
}

/** Erzeugt ein Beispiel-Objekt aus einem Schema (für „Body vorbefüllen"). */
export function exampleFromSchema(
  doc: OpenApiDoc | undefined,
  schema: unknown,
  depth = 0,
  seen: Set<string> = new Set()
): unknown {
  const node = resolveRef(doc, schema);

  if (!node || depth > 6) return null;

  if (Array.isArray(node.allOf)) {
    const merged: Record<string, unknown> = {};
    for (const part of node.allOf) {
      const value = exampleFromSchema(doc, part, depth + 1, seen);
      if (value && typeof value === "object" && !Array.isArray(value)) Object.assign(merged, value);
    }
    return merged;
  }

  for (const combinator of ["oneOf", "anyOf"] as const) {
    const list = node[combinator];
    if (Array.isArray(list) && list.length > 0) return exampleFromSchema(doc, list[0], depth + 1, seen);
  }

  if (node.example !== undefined) return node.example;
  if (node.default !== undefined) return node.default;

  if (Array.isArray(node.enum) && node.enum.length > 0) return node.enum[0];

  const type = typeof node.type === "string" ? node.type : node.properties ? "object" : undefined;

  if (node.properties || type === "object") {
    const result: Record<string, unknown> = {};
    const properties = (node.properties ?? {}) as Record<string, unknown>;

    for (const [key, value] of Object.entries(properties)) {
      const child = resolveRef(doc, value);
      const rawRef = (value as JsonSchema | undefined)?.$ref;
      const ref = typeof rawRef === "string" ? rawRef : undefined;

      if (ref && seen.has(ref)) continue;
      if (ref) seen.add(ref);

      result[key] = exampleFromSchema(doc, child, depth + 1, seen);
    }

    return result;
  }

  if (node.items) return [exampleFromSchema(doc, node.items, depth + 1, seen)];

  switch (type) {
    case "integer":
    case "number":
      return 0;
    case "boolean":
      return false;
    case "string":
      return primitiveExample(typeof node.format === "string" ? node.format : undefined);
    default:
      return null;
  }
}

/** Flache Feldliste des Bodys für die Schema-Hilfe im Formular. */
export function schemaFields(doc: OpenApiDoc | undefined, schema: unknown, depth = 0, maxDepth = 2): SchemaField[] {
  const node = resolveRef(doc, schema);

  if (!node || depth > maxDepth) return [];

  const properties = (node.properties ?? {}) as Record<string, unknown>;
  const required = Array.isArray(node.required) ? (node.required as string[]) : [];
  const rows: SchemaField[] = [];

  for (const [name, raw] of Object.entries(properties)) {
    const child = resolveRef(doc, raw);
    if (!child) continue;

    const refName =
      typeof (raw as JsonSchema)?.$ref === "string"
        ? ((raw as JsonSchema).$ref as string).split("/").pop()
        : undefined;

    const type =
      refName ??
      (typeof child.type === "string"
        ? child.type
        : Array.isArray(child.enum)
          ? "enum"
          : child.properties
            ? "object"
            : "any");

    rows.push({
      name,
      type,
      required: required.includes(name),
      description: typeof child.description === "string" ? child.description : undefined,
      enumValues: Array.isArray(child.enum) ? (child.enum as (string | number)[]) : undefined,
      depth,
    });

    if (depth < maxDepth && (child.properties || child.type === "object")) {
      rows.push(...schemaFields(doc, child, depth + 1, maxDepth));
    }

    if (depth < maxDepth && child.items) {
      const items = resolveRef(doc, child.items);
      if (items?.properties) {
        rows.push(...schemaFields(doc, items, depth + 1, maxDepth));
      }
    }
  }

  return rows;
}

export function prettyJson(value: unknown): string {
  try {
    return JSON.stringify(value, null, 2);
  } catch {
    return String(value);
  }
}

export function tryParseJson(text: string): { ok: true; value: unknown } | { ok: false; error: string } {
  try {
    return { ok: true, value: JSON.parse(text) };
  } catch (error) {
    return { ok: false, error: error instanceof Error ? error.message : String(error) };
  }
}

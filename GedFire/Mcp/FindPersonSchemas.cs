namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// find_person's advertised input and output schemas.
// ---------------------------------------------------------------------------

public static class FindPersonSchemas
{
    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "query": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Name as the user said it; nicknames, prefixes and near spellings match. Unknown is a wildcard."
            },
            "hints": {
              "type": "object",
              "additionalProperties": false,
              "minProperties": 1,
              "description": "Known facts that rank and narrow the candidates. Omit unknowns.",
              "properties": {
                "sex": {
                  "type": "string",
                  "enum": ["M", "F"],
                  "description": "A differing recorded sex ranks lower; it never removes a candidate."
                },
                "birth": {
                  "type": "object",
                  "additionalProperties": false,
                  "minProperties": 1,
                  "description": "Compared only with the birth event.",
                  "properties": {
                    "year": {
                      "type": "integer",
                      "minimum": 1,
                      "maximum": 9999,
                      "description": "Exact or approximate; near years score partly."
                    },
                    "place": {
                      "type": "string",
                      "minLength": 1,
                      "pattern": "\\S",
                      "description": "Free text."
                    }
                  }
                },
                "death": {
                  "type": "object",
                  "additionalProperties": false,
                  "minProperties": 1,
                  "description": "Compared only with the death event.",
                  "properties": {
                    "year": {
                      "type": "integer",
                      "minimum": 1,
                      "maximum": 9999,
                      "description": "Exact or approximate; near years score partly."
                    },
                    "place": {
                      "type": "string",
                      "minLength": 1,
                      "pattern": "\\S",
                      "description": "Free text."
                    }
                  }
                },
                "parents": {
                  "type": "object",
                  "additionalProperties": false,
                  "minProperties": 1,
                  "description": "Give only a role the user identified.",
                  "properties": {
                    "father": {
                      "type": "string",
                      "minLength": 1,
                      "pattern": "\\S",
                      "description": "The father's name."
                    },
                    "mother": {
                      "type": "string",
                      "minLength": 1,
                      "pattern": "\\S",
                      "description": "The mother's name."
                    }
                  }
                },
                "spouse": {
                  "type": "object",
                  "additionalProperties": false,
                  "minProperties": 1,
                  "description": "One marriage: all of it is matched against the same marriage.",
                  "properties": {
                    "name": {
                      "type": "string",
                      "minLength": 1,
                      "pattern": "\\S",
                      "description": "The spouse in that marriage."
                    },
                    "marriage": {
                      "type": "object",
                      "additionalProperties": false,
                      "minProperties": 1,
                      "description": "May be given without name.",
                      "properties": {
                        "year": {
                          "type": "integer",
                          "minimum": 1,
                          "maximum": 9999,
                          "description": "Exact or approximate; near years score partly."
                        },
                        "place": {
                          "type": "string",
                          "minLength": 1,
                          "pattern": "\\S",
                          "description": "Free text."
                        }
                      }
                    }
                  }
                }
              }
            },
            "maxResults": {
              "type": "integer",
              "minimum": 1,
              "maximum": 20,
              "default": 8,
              "description": "Candidates returned, default 8; does not change the verdict or totalMatches."
            }
          },
          "required": ["query"]
        }
        """;

    // One scored shape and a true recall count for every response, no oneOf.
    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "description": "The match decision and scored candidates; scores are 0 to 100, not probabilities.",
          "properties": {
            "matchType": {
              "type": "string",
              "enum": ["none", "single", "candidates"],
              "description": "single: score at least 90 and 10 ahead of the next. none: nobody recalled. Otherwise candidates."
            },
            "confidentMatchXref": {
              "type": ["string", "null"],
              "pattern": "^@[^@]+@$",
              "description": "Set when matchType is single."
            },
            "confidentMatchScore": {
              "type": ["number", "null"],
              "description": "Set when matchType is single."
            },
            "person": {
              "$ref": "#/$defs/ResolvedPersonIdentity",
              "description": "The person's identity and families, when matchType is single."
            },
            "candidates": {
              "type": "array",
              "maxItems": 20,
              "description": "Best first, at most maxResults; empty only for none.",
              "items": { "$ref": "#/$defs/CandidateIdentity" }
            },
            "suggestions": {
              "type": "array",
              "maxItems": 3,
              "description": "With matchType none: up to three near misses by name.",
              "items": { "$ref": "#/$defs/Suggestion" }
            },
            "totalMatches": {
              "type": "integer",
              "minimum": 0,
              "description": "Matches by name before maxResults."
            },
            "truncated": {
              "type": "boolean",
              "description": "maxResults cut the list."
            }
          },
          "required": [
            "matchType", "confidentMatchXref", "confidentMatchScore", "person",
            "candidates", "suggestions", "totalMatches", "truncated"
          ],
          "$defs": {
            "EventIdentity": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "description": "An event, or null when it has no date or place.",
              "properties": {
                "date": {
                  "type": ["string", "null"],
                  "description": "GEDCOM date text."
                },
                "year": {
                  "type": ["integer", "null"],
                  "description": "Year parsed from date."
                },
                "qualifier": {
                  "type": ["string", "null"],
                  "description": "ABT, BEF, AFT and the like."
                },
                "place": {
                  "type": ["string", "null"],
                  "description": "Place text."
                }
              },
              "required": ["date", "year", "qualifier", "place"]
            },
            "ParentsIdentity": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "description": "Parents' names, or null.",
              "properties": {
                "father": {
                  "type": ["string", "null"],
                  "description": "Father's name."
                },
                "mother": {
                  "type": ["string", "null"],
                  "description": "Mother's name."
                }
              },
              "required": ["father", "mother"]
            },
            "CandidateIdentity": {
              "type": "object",
              "additionalProperties": false,
              "description": "One candidate.",
              "properties": {
                "xref": {
                  "type": "string",
                  "pattern": "^@[^@]+@$",
                  "description": "The person's xref."
                },
                "name": { "type": "string", "description": "Display name." },
                "birth": { "$ref": "#/$defs/EventIdentity", "description": "Recorded birth evidence." },
                "death": { "$ref": "#/$defs/EventIdentity", "description": "Recorded death evidence." },
                "parents": { "$ref": "#/$defs/ParentsIdentity", "description": "Recorded parents." },
                "spouses": {
                  "type": "array",
                  "description": "Recorded spouse display names in marriage-date order, undated last.",
                  "items": { "type": "string" }
                },
                "matchScore": {
                  "type": "number",
                  "description": "Ranking score."
                },
                "surnameUnknown": {
                  "type": "boolean",
                  "description": "Surname is Unknown: score capped at 89 unless a year or place hint agrees."
                }
              },
              "required": ["xref", "name", "birth", "death", "parents", "spouses", "matchScore", "surnameUnknown"]
            },
            "SpouseFamilyIdentity": {
              "type": "object",
              "additionalProperties": false,
              "description": "A family the person is a spouse in.",
              "properties": {
                "xref": {
                  "type": "string",
                  "pattern": "^@[^@]+@$",
                  "description": "Family xref."
                },
                "marriageDate": {
                  "type": ["string", "null"],
                  "description": "Marriage date text."
                },
                "spouseName": {
                  "type": ["string", "null"],
                  "description": "The other spouse."
                }
              },
              "required": ["xref", "marriageDate", "spouseName"]
            },
            "FamiliesIdentity": {
              "type": "object",
              "additionalProperties": false,
              "description": "The person's family xrefs.",
              "properties": {
                "asChild": {
                  "type": "array",
                  "description": "As a child.",
                  "items": { "type": "string", "pattern": "^@[^@]+@$" }
                },
                "asParent": {
                  "type": "array",
                  "description": "As a spouse, by marriage date, undated last.",
                  "items": { "$ref": "#/$defs/SpouseFamilyIdentity" }
                }
              },
              "required": ["asChild", "asParent"]
            },
            "ResolvedPersonIdentity": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "description": "A single confident match.",
              "properties": {
                "xref": {
                  "type": "string",
                  "pattern": "^@[^@]+@$",
                  "description": "The person's xref."
                },
                "name": { "type": "string", "description": "Display name." },
                "birth": { "$ref": "#/$defs/EventIdentity", "description": "Recorded birth evidence." },
                "death": { "$ref": "#/$defs/EventIdentity", "description": "Recorded death evidence." },
                "families": { "$ref": "#/$defs/FamiliesIdentity", "description": "Family xrefs." },
                "surnameUnknown": {
                  "type": "boolean",
                  "description": "Surname is Unknown."
                }
              },
              "required": ["xref", "name", "birth", "death", "families", "surnameUnknown"]
            },
            "Suggestion": {
              "type": "object",
              "additionalProperties": false,
              "description": "A near miss by name.",
              "properties": {
                "xref": {
                  "type": "string",
                  "pattern": "^@[^@]+@$",
                  "description": "Person xref."
                },
                "name": { "type": "string", "description": "Display name." },
                "reason": {
                  "type": "string",
                  "enum": ["close spelling", "partial name"],
                  "description": "Why it is near."
                },
                "matchScore": {
                  "type": "number",
                  "description": "Name score."
                }
              },
              "required": ["xref", "name", "reason", "matchScore"]
            }
          }
        }
        """;
}

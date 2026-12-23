use std::collections::{BTreeMap, BTreeSet};

use serde_json::Value;

pub(crate) struct Api {
    pub(crate) operations: Vec<Operation>,
    pub(crate) types: BTreeMap<String, Type>,
    pub(crate) error_codes: Vec<(String, String)>,
    pub(crate) received: BTreeSet<String>,
}

pub(crate) struct Operation {
    pub(crate) name: String,
    pub(crate) asked_of_plugin: bool,
    pub(crate) scopes: Vec<String>,
    pub(crate) since: String,
    pub(crate) summary: String,
    pub(crate) request: String,
    pub(crate) response: String,
}

pub(crate) struct Type {
    pub(crate) doc: String,
    pub(crate) shape: Shape,
}

pub(crate) enum Shape {
    Enum(Vec<(String, String)>),
    Union {
        tag: String,
        variants: Vec<(String, String)>,
    },
    Record(Vec<Member>),
}

pub(crate) struct Member {
    pub(crate) name: String,
    pub(crate) doc: String,
    pub(crate) kind: Kind,
    pub(crate) required: bool,
}

pub(crate) enum Kind {
    Text,
    Bool,
    Byte,
    Int32,
    Int64,
    Number,
    Uuid,
    Time,
    Bytes,
    Any,
    List(Box<Kind>),
    Map(Box<Kind>),
    Nullable(Box<Kind>),
    Named(String),
}

type Read<T> = Result<T, String>;

pub(crate) fn read(document: &Value) -> Read<Api> {
    let definitions = document["$defs"].as_object().ok_or("$defs is missing")?;
    let mut types = BTreeMap::new();
    for (name, schema) in definitions {
        types.insert(
            name.clone(),
            read_type(schema).map_err(|error| format!("{name}: {error}"))?,
        );
    }
    remove_tags(&mut types);
    let operations = document["operations"].as_array().ok_or("operations is missing")?;
    let operations = operations.iter().map(read_operation).collect::<Read<Vec<_>>>()?;
    let code = |code: &Value| Some((code["code"].as_str()?.to_owned(), doc(code)));
    let error_codes = document["errorCodes"].as_array().ok_or("errorCodes is missing")?;
    let error_codes = error_codes
        .iter()
        .map(code)
        .collect::<Option<_>>()
        .ok_or("an error has no code")?;
    let details = document["errorDetails"].as_object().ok_or("errorDetails is missing")?;
    let mut received = BTreeSet::new();
    for name in details.values().filter_map(reference) {
        add_received(&types, &name, &mut received);
    }
    for operation in &operations {
        let name = if operation.asked_of_plugin {
            &operation.request
        } else {
            &operation.response
        };
        add_received(&types, name, &mut received);
    }
    Ok(Api {
        operations,
        types,
        error_codes,
        received,
    })
}

fn add_received(types: &BTreeMap<String, Type>, name: &str, received: &mut BTreeSet<String>) {
    if !received.insert(name.to_owned()) {
        return;
    }
    match types.get(name).map(|r#type| &r#type.shape) {
        Some(Shape::Record(members)) => {
            for name in members.iter().filter_map(|member| named(&member.kind)) {
                add_received(types, name, received);
            }
        }
        Some(Shape::Union { variants, .. }) => {
            for (_, record) in variants {
                add_received(types, record, received);
            }
        }
        Some(Shape::Enum(_)) | None => {}
    }
}

fn named(kind: &Kind) -> Option<&str> {
    match kind {
        Kind::Named(name) => Some(name),
        Kind::List(item) | Kind::Map(item) | Kind::Nullable(item) => named(item),
        _ => None,
    }
}

fn read_operation(operation: &Value) -> Read<Operation> {
    let text = |name: &str| Ok::<_, String>(operation[name].as_str().ok_or(format!("{name} is missing"))?.to_owned());
    Ok(Operation {
        name: text("name")?,
        asked_of_plugin: text("direction")? == "plugin",
        scopes: strings(&operation["scopes"]),
        since: text("since")?,
        summary: text("summary")?,
        request: reference(&operation["request"]).ok_or("the request has no record")?,
        response: reference(&operation["response"]).ok_or("the response has no record")?,
    })
}

fn read_type(schema: &Value) -> Read<Type> {
    let shape = if schema["enum"].is_array() {
        let about = |value: &String| {
            schema["x-enumDescriptions"][value]
                .as_str()
                .unwrap_or_default()
                .to_owned()
        };
        Shape::Enum(
            strings(&schema["enum"])
                .into_iter()
                .map(|value| (value.clone(), about(&value)))
                .collect(),
        )
    } else if let Some(mapping) = schema["discriminator"]["mapping"].as_object() {
        let variant = |(name, record): (&String, &Value)| Some((name.clone(), definition(record.as_str()?)?));
        Shape::Union {
            tag: schema["discriminator"]["propertyName"]
                .as_str()
                .ok_or("the discriminator has no name")?
                .to_owned(),
            variants: mapping
                .iter()
                .map(variant)
                .collect::<Option<_>>()
                .ok_or("a variant has no record")?,
        }
    } else {
        Shape::Record(read_members(schema)?)
    };
    Ok(Type {
        doc: doc(schema),
        shape,
    })
}

fn read_members(schema: &Value) -> Read<Vec<Member>> {
    let properties = schema["properties"].as_object().ok_or("properties are missing")?;
    let required = strings(&schema["required"]);
    let optional = properties
        .keys()
        .map(String::as_str)
        .filter(|name| !required.iter().any(|required| required == name));
    let member = |name: &str, required: bool| {
        let schema = properties.get(name).ok_or(format!("{name} is not described"))?;
        Ok(Member {
            name: name.to_owned(),
            doc: doc(schema),
            kind: read_kind(schema).map_err(|error| format!("{name}: {error}"))?,
            required,
        })
    };
    required
        .iter()
        .map(|name| member(name, true))
        .chain(optional.map(|name| member(name, false)))
        .collect()
}

fn read_kind(schema: &Value) -> Read<Kind> {
    if let Some(name) = reference(schema) {
        return Ok(Kind::Named(name));
    }
    if let Some([value, null]) = schema["anyOf"].as_array().map(Vec::as_slice)
        && null["type"] == "null"
    {
        return Ok(Kind::Nullable(Box::new(read_kind(value)?)));
    }
    Ok(match (schema["type"].as_str(), schema["format"].as_str()) {
        (None, _) => Kind::Any,
        (Some("string"), Some("uuid")) => Kind::Uuid,
        (Some("string"), Some("date-time")) => Kind::Time,
        (Some("string"), _) if schema["contentEncoding"] == "base64" => Kind::Bytes,
        (Some("string"), _) => Kind::Text,
        (Some("boolean"), _) => Kind::Bool,
        (Some("integer"), Some("int64")) => Kind::Int64,
        (Some("integer"), Some("uint8")) => Kind::Byte,
        (Some("integer"), _) => Kind::Int32,
        (Some("number"), _) => Kind::Number,
        (Some("array"), _) => Kind::List(Box::new(read_kind(&schema["items"])?)),
        (Some("object"), _) => Kind::Map(Box::new(read_kind(&schema["additionalProperties"])?)),
        (Some(other), _) => return Err(format!("the type {other} is unknown")),
    })
}

fn remove_tags(types: &mut BTreeMap<String, Type>) {
    let mut tagged = Vec::new();
    for r#type in types.values() {
        if let Shape::Union { tag, variants } = &r#type.shape {
            tagged.extend(variants.iter().map(|(_, record)| (record.clone(), tag.clone())));
        }
    }
    for (record, tag) in tagged {
        if let Some(Type {
            shape: Shape::Record(members),
            ..
        }) = types.get_mut(&record)
        {
            members.retain(|member| member.name != tag);
        }
    }
}

fn reference(schema: &Value) -> Option<String> {
    definition(schema["$ref"].as_str()?)
}

fn definition(path: &str) -> Option<String> {
    Some(path.strip_prefix("#/$defs/")?.to_owned())
}

fn strings(list: &Value) -> Vec<String> {
    list.as_array()
        .into_iter()
        .flatten()
        .filter_map(Value::as_str)
        .map(str::to_owned)
        .collect()
}

fn doc(schema: &Value) -> String {
    schema["description"].as_str().unwrap_or_default().to_owned()
}

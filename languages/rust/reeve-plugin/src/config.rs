use std::collections::BTreeMap;

use serde::de::value::MapDeserializer;
use serde::de::{DeserializeOwned, Deserializer, IntoDeserializer, Visitor};
use serde::forward_to_deserialize_any;

use crate::{Result, json};

type JsonResult<T> = serde_json::Result<T>;
type Reader<'a> = serde_json::Deserializer<serde_json::de::IoRead<&'a [u8]>>;

pub(crate) fn read<T: DeserializeOwned>(json: &str) -> Result<T> {
    let fields: BTreeMap<String, String> = json::read("the configuration", json)?;
    let fields = MapDeserializer::new(fields.into_iter().map(|(name, text)| (name, Field(text))));
    serde_path_to_error::deserialize(fields).or_else(|error: serde_path_to_error::Error<_>| {
        let path = error.path().to_string();
        let reason: serde_json::Error = error.into_inner();
        json::nothing(json).ok_or_else(|| json::unreadable("the configuration", &path, &reason.to_string()))
    })
}

struct Field(String);

impl Field {
    fn parse<V>(self, read: impl FnOnce(&mut Reader<'_>) -> JsonResult<V>) -> JsonResult<V> {
        let mut reader = serde_json::Deserializer::from_reader(self.0.as_bytes());
        let value = read(&mut reader)?;
        reader.end()?;
        Ok(value)
    }
}

impl IntoDeserializer<'_, serde_json::Error> for Field {
    type Deserializer = Self;

    fn into_deserializer(self) -> Self {
        self
    }
}

macro_rules! parsed {
    ($($method:ident)*) => {
        $(fn $method<V: Visitor<'de>>(self, visitor: V) -> JsonResult<V::Value> {
            self.parse(|reader| reader.$method(visitor))
        })*
    };
}

impl<'de> Deserializer<'de> for Field {
    type Error = serde_json::Error;

    fn deserialize_any<V: Visitor<'de>>(self, visitor: V) -> JsonResult<V::Value> {
        visitor.visit_string(self.0)
    }

    fn deserialize_bool<V: Visitor<'de>>(self, visitor: V) -> JsonResult<V::Value> {
        Field(self.0.to_ascii_lowercase()).parse(|reader| reader.deserialize_bool(visitor))
    }

    fn deserialize_option<V: Visitor<'de>>(self, visitor: V) -> JsonResult<V::Value> {
        if self.0.is_empty() {
            visitor.visit_none()
        } else {
            visitor.visit_some(self)
        }
    }

    fn deserialize_newtype_struct<V: Visitor<'de>>(self, _name: &'static str, visitor: V) -> JsonResult<V::Value> {
        visitor.visit_newtype_struct(self)
    }

    fn deserialize_enum<V: Visitor<'de>>(
        self,
        _name: &'static str,
        _variants: &'static [&'static str],
        visitor: V,
    ) -> JsonResult<V::Value> {
        visitor.visit_enum(self.0.into_deserializer())
    }

    fn deserialize_struct<V: Visitor<'de>>(
        self,
        name: &'static str,
        fields: &'static [&'static str],
        visitor: V,
    ) -> JsonResult<V::Value> {
        self.parse(|reader| reader.deserialize_struct(name, fields, visitor))
    }

    fn deserialize_tuple<V: Visitor<'de>>(self, len: usize, visitor: V) -> JsonResult<V::Value> {
        self.parse(|reader| reader.deserialize_tuple(len, visitor))
    }

    parsed! {
        deserialize_i8 deserialize_i16 deserialize_i32 deserialize_i64 deserialize_i128
        deserialize_u8 deserialize_u16 deserialize_u32 deserialize_u64 deserialize_u128
        deserialize_f32 deserialize_f64 deserialize_seq deserialize_map
    }

    forward_to_deserialize_any! {
        char str string bytes byte_buf unit unit_struct tuple_struct identifier ignored_any
    }
}

#[cfg(test)]
mod tests {
    use serde::Deserialize;

    use super::*;

    #[derive(Debug, Deserialize, PartialEq)]
    #[serde(rename_all = "camelCase")]
    struct Config {
        host: String,
        port: u16,
        secure: bool,
        note: Option<String>,
        limit: Option<f64>,
        mode: Mode,
        lamps: Vec<Lamp>,
        #[serde(default)]
        retries: u8,
    }

    #[derive(Debug, Deserialize, PartialEq)]
    #[serde(rename_all = "camelCase")]
    enum Mode {
        Local,
    }

    #[derive(Debug, Deserialize, PartialEq)]
    struct Lamp {
        id: String,
        channel: u8,
    }

    fn with(port: &str, lamps: &str) -> String {
        serde_json::json!({
            "host": "10", "port": port, "secure": "True", "note": "", "limit": "1.5", "mode": "local", "lamps": lamps,
        })
        .to_string()
    }

    #[test]
    fn text_fields_become_the_types_of_the_plugin() {
        let config: Config = read(&with("8080", r#"[{"id":"a","channel":2}]"#)).unwrap();
        assert_eq!(
            config,
            Config {
                host: "10".into(),
                port: 8080,
                secure: true,
                note: None,
                limit: Some(1.5),
                mode: Mode::Local,
                lamps: vec![Lamp {
                    id: "a".into(),
                    channel: 2
                }],
                retries: 0,
            }
        );
    }

    #[test]
    fn a_wrong_field_is_named_without_its_value() {
        let error = read::<Config>(&with("\"hunter2\"", "[]")).unwrap_err();
        assert!(error.message().contains("'port'"), "{error}");
        assert!(!error.message().contains("hunter2"), "{error}");
    }

    #[test]
    fn a_wrong_value_inside_a_field_has_its_path() {
        let error = read::<Config>(&with("1", r#"[{"id":"a","channel":"hunter2"}]"#)).unwrap_err();
        assert!(error.message().contains("lamps[0].channel"), "{error}");
        assert!(!error.message().contains("hunter2"), "{error}");
    }

    #[test]
    fn a_configuration_that_is_not_read_may_have_any_field() {
        assert_eq!(read::<()>("{}"), Ok(()));
        assert_eq!(read::<()>(&with("8080", "[]")), Ok(()));
    }

    #[test]
    fn a_missing_field_is_named() {
        let error = read::<Config>("{}").unwrap_err();
        assert!(error.message().contains("`host`"), "{error}");
    }
}

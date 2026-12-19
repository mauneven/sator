use crate::models::{RssItemDto, RssRuleDto};
use regex::RegexBuilder;

/// Lightweight, dependency-free RSS 2.0 / Atom XML parser tailored for torrent feeds.
pub fn parse_rss_xml(xml: &str) -> (String, Vec<RssItemDto>) {
    let feed_title = extract_tag_text(xml, "title")
        .map(decode_xml_entities)
        .filter(|s| !s.is_empty())
        .unwrap_or_else(|| "RSS Feed".to_string());

    let mut items = Vec::new();
    let blocks = extract_blocks(xml, "item");
    let blocks = if blocks.is_empty() {
        extract_blocks(xml, "entry")
    } else {
        blocks
    };

    for (idx, block) in blocks.into_iter().enumerate() {
        let title = extract_tag_text(block, "title")
            .map(decode_xml_entities)
            .unwrap_or_else(|| format!("Item {}", idx + 1));

        let guid = extract_tag_text(block, "guid")
            .or_else(|| extract_tag_text(block, "id"))
            .map(decode_xml_entities);

        let link = extract_tag_text(block, "link")
            .or_else(|| extract_attr(block, "link", "href"))
            .map(decode_xml_entities)
            .unwrap_or_default();

        let enclosure_url = extract_attr(block, "enclosure", "url").map(decode_xml_entities);
        let enclosure_len = extract_attr(block, "enclosure", "length")
            .and_then(|s| s.parse::<u64>().ok());

        let magnet_tag = extract_tag_text(block, "torrent:magnetURI")
            .or_else(|| extract_tag_text(block, "magnetURI"))
            .map(decode_xml_entities);

        let info_hash_tag = extract_tag_text(block, "torrent:infoHash")
            .or_else(|| extract_tag_text(block, "infoHash"))
            .map(decode_xml_entities);

        let torrent_url = if let Some(m) = magnet_tag.filter(|s| s.starts_with("magnet:")) {
            m
        } else if let Some(enc) = enclosure_url.filter(|s| !s.is_empty()) {
            enc
        } else if link.starts_with("magnet:") || link.ends_with(".torrent") {
            link.clone()
        } else if let Some(ih) = info_hash_tag.filter(|s| s.len() == 40) {
            format!("magnet:?xt=urn:btih:{ih}")
        } else {
            link.clone()
        };

        let published = extract_tag_text(block, "pubDate")
            .or_else(|| extract_tag_text(block, "updated"))
            .or_else(|| extract_tag_text(block, "published"))
            .map(decode_xml_entities)
            .unwrap_or_default();

        let id = guid
            .filter(|s| !s.is_empty())
            .unwrap_or_else(|| {
                if !torrent_url.is_empty() {
                    torrent_url.clone()
                } else {
                    format!("{title}#{idx}")
                }
            });

        if !torrent_url.is_empty() {
            items.push(RssItemDto {
                id,
                title,
                link,
                torrent_url,
                published,
                size_bytes: enclosure_len,
                downloaded: false,
            });
        }
    }

    (feed_title, items)
}

pub fn rule_matches(rule: &RssRuleDto, feed_id: &str, item_title: &str) -> bool {
    if !rule.enabled {
        return false;
    }
    if !rule.feed_ids.is_empty() && !rule.feed_ids.iter().any(|id| id == feed_id) {
        return false;
    }

    let must = rule.must_contain.trim();
    let must_not = rule.must_not_contain.trim();
    let mut lower_title: Option<String> = None;

    if !must.is_empty() {
        if rule.use_regex {
            let Ok(re) = RegexBuilder::new(must).case_insensitive(true).build() else {
                return false;
            };
            if !re.is_match(item_title) {
                return false;
            }
        } else {
            let lower = lower_title.get_or_insert_with(|| item_title.to_lowercase());
            for token in must.split_whitespace() {
                if token.bytes().all(|b| !b.is_ascii_uppercase()) && token.is_ascii() {
                    if !lower.contains(token) {
                        return false;
                    }
                } else if !lower.contains(&token.to_lowercase()) {
                    return false;
                }
            }
        }
    }

    if !must_not.is_empty() {
        if rule.use_regex {
            if let Ok(re) = RegexBuilder::new(must_not).case_insensitive(true).build() {
                if re.is_match(item_title) {
                    return false;
                }
            }
        } else {
            let lower = lower_title.get_or_insert_with(|| item_title.to_lowercase());
            for token in must_not.split_whitespace() {
                if token.bytes().all(|b| !b.is_ascii_uppercase()) && token.is_ascii() {
                    if lower.contains(token) {
                        return false;
                    }
                } else if lower.contains(&token.to_lowercase()) {
                    return false;
                }
            }
        }
    }

    true
}

fn extract_blocks<'a>(xml: &'a str, tag: &str) -> Vec<&'a str> {
    let open = format!("<{tag}");
    let close = format!("</{tag}>");
    let mut out = Vec::new();
    let mut pos = 0;

    while let Some(start_rel) = xml[pos..].find(&open) {
        let start = pos + start_rel;
        let after_tag = start + open.len();
        let Some(next_ch) = xml[after_tag..].chars().next() else {
            break;
        };
        if next_ch != '>' && !next_ch.is_whitespace() {
            pos = after_tag;
            continue;
        }
        let Some(gt_rel) = xml[after_tag..].find('>') else {
            break;
        };
        let body_start = after_tag + gt_rel + 1;
        let Some(end_rel) = xml[body_start..].find(&close) else {
            break;
        };
        let body_end = body_start + end_rel;
        out.push(&xml[body_start..body_end]);
        pos = body_end + close.len();
    }
    out
}

fn extract_tag_text(block: &str, tag: &str) -> Option<String> {
    let open = format!("<{tag}");
    let close = format!("</{tag}>");
    let mut pos = 0;
    while let Some(start_rel) = block[pos..].find(&open) {
        let start = pos + start_rel;
        let after_tag = start + open.len();
        let next_ch = block[after_tag..].chars().next()?;
        if next_ch != '>' && !next_ch.is_whitespace() && next_ch != '/' {
            pos = after_tag;
            continue;
        }
        let gt_rel = block[after_tag..].find('>')?;
        if block[after_tag..after_tag + gt_rel].trim_end().ends_with('/') {
            pos = after_tag + gt_rel + 1;
            continue;
        }
        let body_start = after_tag + gt_rel + 1;
        let end_rel = block[body_start..].find(&close)?;
        let raw = block[body_start..body_start + end_rel].trim();
        return Some(strip_cdata(raw).trim().to_string());
    }
    None
}

fn extract_attr(block: &str, tag: &str, attr: &str) -> Option<String> {
    let open = format!("<{tag}");
    let mut pos = 0;
    while let Some(start_rel) = block[pos..].find(&open) {
        let start = pos + start_rel;
        let after_tag = start + open.len();
        let next_ch = block[after_tag..].chars().next()?;
        if next_ch != '>' && !next_ch.is_whitespace() {
            pos = after_tag;
            continue;
        }
        let gt_rel = block[after_tag..].find('>')?;
        let header = &block[after_tag..after_tag + gt_rel];
        for quote in ['"', '\''] {
            let needle = format!("{attr}={quote}");
            if let Some(a_idx) = header.find(&needle) {
                let val_start = a_idx + needle.len();
                if let Some(val_end) = header[val_start..].find(quote) {
                    return Some(header[val_start..val_start + val_end].to_string());
                }
            }
        }
        pos = after_tag + gt_rel + 1;
    }
    None
}

fn strip_cdata(s: &str) -> &str {
    if let Some(inner) = s.strip_prefix("<![CDATA[") {
        if let Some(stripped) = inner.strip_suffix("]]>") {
            return stripped;
        }
    }
    s
}

fn decode_xml_entities(input: String) -> String {
    if !input.contains('&') {
        return input;
    }
    input
        .replace("&amp;", "&")
        .replace("&lt;", "<")
        .replace("&gt;", ">")
        .replace("&quot;", "\"")
        .replace("&apos;", "'")
        .replace("&#39;", "'")
}

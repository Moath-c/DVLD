# Country display names

Migration 010 uses the English territory names from Unicode CLDR 49, pinned at revision `96e54b273d2da4ec6fbad350ba19ff23fa24a588`. English territory names are copyright © 1991–2026 Unicode, Inc. The region validity data is copyright © 1991–2024 Unicode, Inc. Both data files declare `Unicode-3.0`. The complete Unicode License V3 and copyright notice accompany the extract. The notice applies to the CLDR data. [Release 49](https://cldr.unicode.org/downloads/cldr-49) · [Pinned English names](https://github.com/unicode-org/cldr/blob/96e54b273d2da4ec6fbad350ba19ff23fa24a588/common/main/en.xml) · [Pinned region validity data](https://github.com/unicode-org/cldr/blob/96e54b273d2da4ec6fbad350ba19ff23fa24a588/common/validity/region.xml) · [Bundled license](../../Database/ThirdParty/unicode-cldr-49-LICENSE.txt)

## Reproduce the extract

1. Fetch `common/main/en.xml` and `common/validity/region.xml` at the pinned revision. Verify their SHA-256 digests.

   | File | SHA-256 |
   | --- | --- |
   | `en.xml` | `f8cbf26964d0e349fc96d9e5a56292edcbaab25c8e64177ca4f111773dfb79cf` |
   | `region.xml` | `e751e0eedd46b52c38f3cdb72b0fab61ac8b48e052e8b28ba74b6ac26c4c8cb1` |

2. Read `idValidity/id` with `type="region"` and `idStatus="regular"`. Split its text on whitespace and expand CLDR’s compact ranges, for example `BA~B` becomes `BA` and `BB`.
3. Remove `AC`, `CP`, `CQ`, `DG`, `EA`, `IC`, `TA`, and `XK`. These are additional CLDR region identifiers outside DVLD’s 249-code catalog. The resulting set matches the former migration exactly.
4. For each code, take the `localeDisplayNames/territories/territory` element whose only attribute is that `type`. This selects the default English name. Sort rows by the two-letter code. Emit SQL Unicode literals, double embedded apostrophes, and encode non-ASCII characters with `NCHAR` so the migration stays portable across SQLCMD input code pages.
5. Verify the resulting `code=label` lines. With LF separators, no final newline, and UTF-16LE encoding, their SHA-256 is `28097df57992143de4fbad31ce2ba42c21d80fe8628eef17146def19955e8f83`. The isolated SQL test verifies this digest against the initialized database. [Migration 010](../../Database/10_iso_countries.sql) · [Country regression](../../Tests/VerifyCountryCatalog.sql)

## Existing databases and display changes

`dvld.Countries.CountryCode` is the country key and the value referenced by `dvld.People.CountryCode`. Migration 010 inserts missing codes and preserves existing labels, keys, person rows, relationships, and the original migration timestamp. Replaying the current initializer on an already populated database leaves its catalog intact. If an existing customized name collides with the unique name of a missing entry, the migration rolls back. Review that conflict locally before retrying.

The following 36 codes have different default display names compared with the earlier seed. Existing rows keep their saved names. The other 213 labels are identical.

| Code | CLDR 49 default |
| --- | --- |
| AG | Antigua & Barbuda |
| BA | Bosnia & Herzegovina |
| BL | St. Barthélemy |
| BN | Brunei |
| BQ | Caribbean Netherlands |
| CD | Congo - Kinshasa |
| CG | Congo - Brazzaville |
| CI | Côte d’Ivoire |
| CV | Cape Verde |
| FK | Falkland Islands |
| FM | Micronesia |
| GS | South Georgia & South Sandwich Islands |
| HK | Hong Kong SAR China |
| HM | Heard Island & McDonald Islands |
| KN | St. Kitts & Nevis |
| LC | St. Lucia |
| MF | St. Martin |
| MM | Myanmar (Burma) |
| MO | Macao SAR China |
| PM | St. Pierre & Miquelon |
| PN | Pitcairn Islands |
| PS | Palestinian Territories |
| RU | Russia |
| SH | St. Helena, Ascension & Tristan da Cunha |
| SJ | Svalbard & Jan Mayen |
| ST | São Tomé & Príncipe |
| SX | Sint Maarten |
| TC | Turks & Caicos Islands |
| TF | French Southern and Antarctic Lands |
| TT | Trinidad & Tobago |
| UM | U.S. Outlying Islands |
| VA | Vatican City |
| VC | St. Vincent & Grenadines |
| VG | British Virgin Islands |
| VI | U.S. Virgin Islands |
| WF | Wallis & Futuna |

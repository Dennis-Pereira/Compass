# UBL 2.3 schemas (official, unmodified)

Source: OASIS Universal Business Language (UBL) Version 2.3, OASIS Standard (os-UBL-2.3)
<https://docs.oasis-open.org/ubl/os-UBL-2.3/xsd/>

Contents: `maindoc/UBL-Invoice-2.3.xsd` and the `common/` modules it imports or includes
(its complete dependency closure, 16 files, 3,572,869 bytes, following every `xsd:import`/`xsd:include` and the
unprefixed `import` elements of the W3C xmldsig copies). Filenames, namespaces and content are byte-identical to
upstream.

Embedded into `Compass.Dbn` under the logical names `UBL-2.3/xsd/{maindoc|common}/{file}` and resolved only from
these embedded resources at runtime (no network access). None of the files contains a DTD (the W3C DOCTYPE of
`common/UBL-xmldsig-core-schema-2.3.xsd` appears only inside a comment), so schemas and instance documents are
both read with DTDs prohibited.

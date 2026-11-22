import React from 'react';
import Label from 'Components/Label';
import { kinds } from 'Helpers/Props';
import ReleaseAttribute from 'typings/ReleaseAttribute';
import translate from 'Utilities/String/translate';

export function getReleaseAttributeName(attribute: ReleaseAttribute) {
  return translate(
    `ReleaseAttribute${attribute.charAt(0).toUpperCase()}${attribute.slice(1)}`
  );
}

// History data carries the flags enum as text, e.g. "DualAudio, Hevc"
export function parseReleaseAttributes(value?: string) {
  return (value ?? '')
    .split(',')
    .map((name) => name.trim())
    .filter((name) => name && name !== 'None')
    .map(
      (name) => `${name.charAt(0).toLowerCase()}${name.slice(1)}`
    ) as ReleaseAttribute[];
}

interface ReleaseAttributesProps {
  attributes?: ReleaseAttribute[];
}

function ReleaseAttributes({ attributes = [] }: ReleaseAttributesProps) {
  return (
    <>
      {attributes.map((attribute) => (
        <Label key={attribute} kind={kinds.INFO}>
          {getReleaseAttributeName(attribute)}
        </Label>
      ))}
    </>
  );
}

export default ReleaseAttributes;

import {
  AutoLink,
  BlockQuote,
  Bold,
  Essentials,
  Heading,
  Image,
  ImageCaption,
  ImageInsert,
  ImageInsertViaUrl,
  ImageResize,
  ImageStyle,
  ImageToolbar,
  Italic,
  Link,
  LinkImage,
  List,
  Paragraph,
  Table,
  TableCaption,
  TableCellProperties,
  TableColumnResize,
  TableProperties,
  TableToolbar,
} from 'ckeditor5'

export const textPlugins = [
  Essentials, Paragraph, Heading, Bold, Italic, Link, AutoLink, List, BlockQuote,
]

export const mediaPlugins = [
  Image, ImageCaption, ImageInsert, ImageInsertViaUrl, ImageResize, ImageStyle,
  ImageToolbar, LinkImage, Table, TableCaption, TableCellProperties,
  TableColumnResize, TableProperties, TableToolbar,
]

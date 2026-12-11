// TipTap extensions that keep layout markup as written (TiptapLayoutModule): containers stay containers with every attribute, their text stays
// editable. MailMentionHtml (layout) only hands in what these keep: no element that holds text and blocks side by side, no event handlers.
// Same URL as MudExTiptapEdit.js imports, so the editor and these share one Tiptap/ProseMirror instance.
import { Mention, TextStyle, Placeholder } from '../MudExRichTextEditor/lib/tiptap/tiptap.bundle.js';

// the bundle exports no Node, Mark or Extension; its extensions are instances of them
const Node = Mention.constructor;
const Mark = TextStyle.constructor;
const Extension = Placeholder.constructor;

// tags HTML lays out as blocks (also those the editor shows as chips): a container holding one of them holds blocks
const blocks = new Set(['address', 'article', 'aside', 'blockquote', 'details', 'dialog', 'dd', 'div', 'dl', 'dt', 'fieldset', 'figcaption', 'figure', 'footer',
    'form', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'header', 'hgroup', 'hr', 'li', 'main', 'menu', 'nav', 'ol', 'p', 'pre', 'section', 'summary', 'table', 'ul']);
const containers = ['div', 'section', 'header', 'footer', 'nav', 'main', 'article', 'aside', 'figure', 'figcaption', 'address', 'blockquote', 'ul', 'ol', 'li'];
const inlines = ['a', 'span', 'small', 'b', 'i', 'strong', 'em', 'u', 's', 'del', 'strike', 'ins', 'mark', 'sub', 'sup', 'abbr', 'cite', 'q', 'time', 'kbd',
    'code', 'dfn', 'var', 'samp', 'bdi', 'bdo'];

const attributesOf = el => Object.fromEntries([...el.attributes].map(a => [a.name, a.value]));
const holdsBlocks = el => [...el.children].some(child => blocks.has(child.localName));
// tag and attributes are read by the parse rules below, never from an attribute of that name
const element = tag => ({
    tag: { default: tag, rendered: false, parseHTML: () => null },
    attrs: { default: {}, rendered: false, parseHTML: () => null },
});

// a container of blocks (a page, a card, a list); priority over the editor's own rules for blockquote and lists
const Box = Node.create({
    name: 'cwBox',
    group: 'block',
    content: 'block+',
    defining: true,
    addAttributes: () => element('div'),
    parseHTML: () => containers.map(tag => ({ tag, priority: 60, getAttrs: el => holdsBlocks(el) && { tag, attrs: attributesOf(el) } })),
    renderHTML: ({ node }) => [node.attrs.tag, node.attrs.attrs, 0],
});

// a container of text (a label, a list item, a caption): Tiptap would wrap its text in a paragraph
const Text = Node.create({
    name: 'cwText',
    group: 'block',
    content: 'inline*',
    addAttributes: () => element('div'),
    parseHTML: () => containers.map(tag => ({ tag, priority: 60, getAttrs: el => !holdsBlocks(el) && { tag, attrs: attributesOf(el) } })),
    renderHTML: ({ node }) => [node.attrs.tag, node.attrs.attrs, 0],
});

// any inline element with its attributes; several at once and nested (a link around a span), unlike the editor's marks, which also rename b, i, del
const Inline = Mark.create({
    name: 'cwInline',
    excludes: '',
    inclusive: false,
    addAttributes: () => element('span'),
    parseHTML: () => inlines.map(tag => ({ tag, priority: 60, getAttrs: el => !el.matches('span.mention') && { tag, attrs: attributesOf(el) } })),
    renderHTML: ({ mark }) => [mark.attrs.tag, mark.attrs.attrs, 0],
});

// an image inside text (the editor's own is a block)
const Image = Node.create({
    name: 'cwImage',
    group: 'inline',
    inline: true,
    atom: true,
    draggable: true,
    addAttributes: () => element('img'),
    parseHTML: () => [{ tag: 'img', priority: 60, getAttrs: el => ({ tag: 'img', attrs: attributesOf(el) }) }],
    renderHTML: ({ node }) => ['img', node.attrs.attrs],
});

// Enter in a container of text splits it into two of the same kind (a new list item, not a paragraph); class, role and aria-* on the editor's own
// paragraphs, headings and rules; the content class on the text area, so the page's styles apply while writing
const Layout = contentClass => Extension.create({
    name: 'cwLayout',
    priority: 1000,
    addGlobalAttributes: () => [{
        types: ['paragraph', 'heading', 'horizontalRule', 'hardBreak'],
        attributes: {
            htmlAttrs: {
                default: null,
                // a heading's class does not belong on the paragraph Enter makes after it
                keepOnSplit: false,
                // style stays with the editor's own attributes (text-align)
                parseHTML: el => {
                    const attrs = attributesOf(el);
                    delete attrs.style;
                    return Object.keys(attrs).length ? attrs : null;
                },
                renderHTML: attrs => attrs.htmlAttrs ?? {},
            },
        },
    }],
    addKeyboardShortcuts() {
        return {
            Enter: ({ editor }) => editor.commands.command(({ tr, state, dispatch }) => {
                const parent = state.selection.$from.parent;
                if (parent.type.name !== 'cwText') return false;
                if (dispatch) {
                    tr.deleteSelection();
                    tr.split(tr.selection.from, 1, [{ type: parent.type, attrs: parent.attrs }]).scrollIntoView();
                }
                return true;
            }),
        };
    },
    onCreate() {
        const view = this.editor.view;
        if (contentClass) view.setProps({ attributes: { ...view.props.attributes, class: contentClass } });
    },
});

export function create(options) {
    return {
        getExtensions: () => [Box, Text, Inline, Image, Layout(options?.contentClass)],
    };
}

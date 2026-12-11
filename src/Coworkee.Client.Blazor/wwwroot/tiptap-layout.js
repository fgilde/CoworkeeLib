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

// any inline element with its attributes; several at once and nested (a link around a span), unlike the editor's marks, which also rename b, i, del.
// Each element read gets a key of its own (never written), so two equal spans side by side stay two
let keys = 0;
const Inline = Mark.create({
    name: 'cwInline',
    excludes: '',
    inclusive: false,
    addAttributes: () => ({ ...element('span'), key: { default: null, rendered: false, parseHTML: () => null } }),
    parseHTML: () => inlines.map(tag => ({ tag, priority: 60, getAttrs: el => !el.matches('span.mention') && { tag, attrs: attributesOf(el), key: ++keys } })),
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

// the kept list (ul or ol) around the selection and its position, null outside one
const keptList = $pos => {
    for (let depth = $pos.depth; depth > 0; depth--) {
        const node = $pos.node(depth);
        if ((node.type.name === 'cwBox' || node.type.name === 'cwText') && (node.attrs.tag === 'ul' || node.attrs.tag === 'ol')) return { node, pos: $pos.before(depth) };
    }
    return null;
};
const inKeptList = $pos => {
    const parent = $pos.node($pos.depth - 1);
    return parent && (parent.type.name === 'cwBox' || parent.type.name === 'cwText') && ['ul', 'ol', 'li'].includes(parent.attrs.tag);
};

// the kept link (a cwInline a) at a position and the range it covers in its text block
const keptLink = $pos => {
    const mark = [...$pos.marks(), ...($pos.nodeAfter?.marks ?? []), ...($pos.nodeBefore?.marks ?? [])].find(m => m.type.name === 'cwInline' && m.attrs.tag === 'a');
    if (!mark) return null;
    const parent = $pos.parent, start = $pos.start();
    let index = $pos.index(), offset = 0;
    if (!parent.maybeChild(index)?.marks.some(m => m.eq(mark))) index--;
    if (index < 0) return null;
    for (let i = 0; i < index; i++) offset += parent.child(i).nodeSize;
    let from = start + offset, to = from + parent.child(index).nodeSize;
    for (let i = index - 1; i >= 0 && parent.child(i).marks.some(m => m.eq(mark)); i--) from -= parent.child(i).nodeSize;
    for (let i = index + 1; i < parent.childCount && parent.child(i).marks.some(m => m.eq(mark)); i++) to += parent.child(i).nodeSize;
    return { mark, from, to };
};

// a command of another extension (the editor's own toggleBulletList, setLink, ...), resolved as Tiptap resolves fields of extended extensions
const field = (extension, name, context) => {
    if (extension.config[name] === undefined && extension.parent) return field(extension.parent, name, context);
    const value = extension.config[name];
    return typeof value === 'function' ? value.bind({ ...context, parent: extension.parent ? field(extension.parent, name, context) : null }) : value;
};
const original = (editor, extensionName, command) => {
    const extension = editor.extensionManager.extensions.find(e => e.name === extensionName);
    const add = extension && field(extension, 'addCommands', { name: extension.name, options: extension.options, storage: editor.extensionStorage[extension.name], editor, type: editor.schema.nodes[extension.name] ?? editor.schema.marks[extension.name] });
    return add?.()[command];
};

// the toolbar's list and link buttons on kept lists and links: the same list button again takes the item out of the list, the other one switches ul and ol
// (class and the rest stay), the link button edits or removes the href of a kept link. Elsewhere the editor's own commands run. The lowest priority, so
// these come last and win over the editor's commands of the same name; isActive and getAttributes report kept lists and links to the toolbar
const Commands = Extension.create({
    name: 'cwLayoutCommands',
    priority: 1,
    addCommands() {
        const editor = this.editor;
        const toggleList = (tag, extensionName, command) => (...args) => props => {
            const { tr, state, dispatch } = props;
            const list = keptList(state.selection.$from);
            if (!list) return original(editor, extensionName, command)(...args)(props);
            if (!dispatch) return true;
            if (list.node.attrs.tag !== tag) {
                tr.setNodeMarkup(list.pos, null, { ...list.node.attrs, tag });
                return true;
            }
            // out of the list: a text item becomes a paragraph, then the block moves up until no list or item holds it
            if (state.selection.$from.parent.type.name === 'cwText') tr.setBlockType(tr.selection.from, tr.selection.to, state.schema.nodes.paragraph);
            for (let i = 0; i < 8 && inKeptList(tr.selection.$from); i++) {
                const range = tr.selection.$from.blockRange(tr.selection.$to);
                if (!range) break;
                tr.lift(range, range.depth - 1);
            }
            return true;
        };
        return {
            toggleBulletList: toggleList('ul', 'bulletList', 'toggleBulletList'),
            toggleOrderedList: toggleList('ol', 'orderedList', 'toggleOrderedList'),
            extendMarkRange: (typeOrName, attributes) => props => {
                const link = (typeOrName === 'link' || typeOrName?.name === 'link') && keptLink(props.state.selection.$from);
                if (!link) return original(editor, 'commands', 'extendMarkRange')(typeOrName, attributes)(props);
                if (props.dispatch) props.tr.setSelection(props.state.selection.constructor.create(props.tr.doc, link.from, link.to));
                return true;
            },
            setLink: attributes => props => {
                const link = keptLink(props.state.selection.$from);
                if (!link) return original(editor, 'link', 'setLink')(attributes)(props);
                if (props.dispatch) {
                    props.tr.removeMark(link.from, link.to, link.mark)
                        .addMark(link.from, link.to, link.mark.type.create({ ...link.mark.attrs, attrs: { ...link.mark.attrs.attrs, href: attributes.href } }));
                }
                return true;
            },
            unsetLink: () => props => {
                const link = keptLink(props.state.selection.$from);
                if (!link) return original(editor, 'link', 'unsetLink')()(props);
                if (props.dispatch) props.tr.removeMark(link.from, link.to, link.mark);
                return true;
            },
        };
    },
    onBeforeCreate() {
        const editor = this.editor;
        const isActive = editor.isActive.bind(editor), getAttributes = editor.getAttributes.bind(editor);
        const list = () => keptList(editor.state.selection.$from)?.node.attrs.tag;
        editor.isActive = (name, attributes) => (name === 'bulletList' && list() === 'ul') || (name === 'orderedList' && list() === 'ol')
            || (name === 'link' && !!keptLink(editor.state.selection.$from)) || isActive(name, attributes);
        editor.getAttributes = name => {
            const link = name === 'link' && keptLink(editor.state.selection.$from);
            return link ? { ...link.mark.attrs.attrs } : getAttributes(name);
        };
    },
});

export function create(options) {
    return {
        getExtensions: () => [Box, Text, Inline, Image, Layout(options?.contentClass), Commands],
    };
}

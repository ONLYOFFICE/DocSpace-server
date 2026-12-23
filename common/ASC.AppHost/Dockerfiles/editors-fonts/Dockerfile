# The editors image with the work of its start done at build time: AllFonts.js, the font thumbnails, the presentation
# themes and the js caches. The image generates them on every start otherwise, and restarts its converter after that.
# The layer is cached per base image, so a new editors image is generated again, once. "true" is the script's
# data-container mode: generate and restart nothing, as no service runs during a build.
ARG EDITORS_IMAGE
FROM ${EDITORS_IMAGE}
RUN documentserver-generate-allfonts.sh true

// File download functions for DocumentViewer
window.fileOperations = {
    // Download file from base64 content
    downloadFromBase64: function (fileName, base64Content, contentType) {
        try {
            // Convert base64 to blob
            var byteCharacters = atob(base64Content);
            var byteNumbers = new Array(byteCharacters.length);
            for (var i = 0; i < byteCharacters.length; i++) {
                byteNumbers[i] = byteCharacters.charCodeAt(i);
            }
            var byteArray = new Uint8Array(byteNumbers);
            var blob = new Blob([byteArray], { type: contentType || 'application/octet-stream' });

            // Create download link
            var url = window.URL.createObjectURL(blob);
            var link = document.createElement('a');
            link.href = url;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();

            // Cleanup
            document.body.removeChild(link);
            window.URL.revokeObjectURL(url);

            return true;
        } catch (error) {
            console.error('Error downloading file:', error);
            return false;
        }
    },

    // Download file from byte array
    downloadFromBytes: function (fileName, byteArray, contentType) {
        try {
            var blob = new Blob([byteArray], { type: contentType || 'application/octet-stream' });
            var url = window.URL.createObjectURL(blob);
            var link = document.createElement('a');
            link.href = url;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            window.URL.revokeObjectURL(url);
            return true;
        } catch (error) {
            console.error('Error downloading file:', error);
            return false;
        }
    },

    // Export JSON data
    exportJson: function (fileName, jsonData) {
        try {
            var blob = new Blob([jsonData], { type: 'application/json' });
            var url = window.URL.createObjectURL(blob);
            var link = document.createElement('a');
            link.href = url;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            window.URL.revokeObjectURL(url);
            return true;
        } catch (error) {
            console.error('Error exporting JSON:', error);
            return false;
        }
    }
};
